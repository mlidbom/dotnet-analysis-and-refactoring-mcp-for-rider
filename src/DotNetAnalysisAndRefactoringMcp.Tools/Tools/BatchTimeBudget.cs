#nullable enable
using System;
using System.Globalization;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.ToolCallRecords;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   How long a batch of edits, such as <see cref="RenameSymbolTool"/>'s <c>renames</c>, may go on starting edits, so that its
///   answer reaches the caller before the caller gives up on the call: until 15 seconds before the caller's deadline
///   (<see cref="CallersDeadline"/>), 40 seconds after the tools took up the call when the deadline is the usual 55.
/// </summary>
/// <remarks>
///   <para>
///     Claude Code and Codex give up on a call after about a minute, and the standalone primary answers by itself at 55
///     seconds that Rider hasn't answered. The batch's edits still land then, but its caller learns nothing of any of
///     them. The time after the budget is for an edit slower than every one before it, and for the answer.
///   </para>
///   <para>
///     The primary gives the tools what is left of its deadline, less after a warm-up that took most of it. Until
///     2026-12-03 the budget was 40 seconds whatever was left: a batch after a long warm-up went on starting edits past
///     the primary's deadline, and its answer came after the caller had given up.
///   </para>
///   <para>
///     A count of edits stood in for it until 2026-12-03, at most 16 renames a call: a parameter's rename takes about
///     0.2 seconds, and one that changes hundreds of files up to 16.
///   </para>
/// </remarks>
/// <remarks>
///   <para>
///     An edit starts only while the time since the call began and the slowest edit of the batch so far fit within the
///     budget: an edit started late that took as long as that one would answer after the client gave up. With 15 seconds
///     or less of the deadline left, none starts, and the call is answered at once, with why (<see cref="NoEditCanStart"/>).
///   </para>
///   <para>
///     Counted by the clock of the call's <see cref="ToolCallRecord"/>, from when the tools took up the call, as the
///     deadline is.
///   </para>
///   <para>
///     <c>DOTNET_ANALYSIS_AND_REFACTORING_MCP_BATCH_SECONDS</c> in Rider's environment sets a shorter budget, which the
///     deadline can shorten further: the specifications' sandbox Rider has 10 seconds, so that a batch runs out of time
///     in seconds.
///   </para>
/// </remarks>
sealed class BatchTimeBudget
{
   /// <summary>The environment variable that sets another budget, in seconds, for every batch of a Rider.</summary>
   public const string SecondsVariable = "DOTNET_ANALYSIS_AND_REFACTORING_MCP_BATCH_SECONDS";

   /// <summary>The time before the caller's deadline that is left for an edit slower than every one before it, and for the answer.</summary>
   static readonly TimeSpan ForTheSlowestEditAndTheAnswer = TimeSpan.FromSeconds(15);

   readonly ToolCallRecord _call;
   readonly CallersDeadline _deadline;

   /// <summary>The budget the deadline leaves: <see cref="ForTheSlowestEditAndTheAnswer"/> before it.</summary>
   readonly TimeSpan _beforeTheDeadline;

   /// <summary>The budget <see cref="SecondsVariable"/> sets, when it sets one.</summary>
   readonly TimeSpan? _setByTheEnvironment;

   TimeSpan _slowestEdit;
   TimeSpan? _stoppedAt;

   public BatchTimeBudget(ToolCallRecord call, CallersDeadline deadline)
   {
      _call = call;
      _deadline = deadline;
      _beforeTheDeadline = deadline.Within > ForTheSlowestEditAndTheAnswer ? deadline.Within - ForTheSlowestEditAndTheAnswer : TimeSpan.Zero;
      _setByTheEnvironment = Environment.GetEnvironmentVariable(SecondsVariable) is { Length: > 0 } seconds
                                ? TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture))
                                : null;
   }

   TimeSpan Budget => _setByTheEnvironment < _beforeTheDeadline ? _setByTheEnvironment.Value : _beforeTheDeadline;

   /// <summary>
   ///   Whether another edit may start: the time since the call began and the slowest edit so far fit within the budget.
   ///   Once one may not, none may.
   /// </summary>
   public bool AllowsAnotherEdit
   {
      get
      {
         if(_stoppedAt == null && _call.SinceItBegan + _slowestEdit >= Budget)
            _stoppedAt = _call.SinceItBegan;
         return _stoppedAt == null;
      }
   }

   /// <summary>
   ///   Whether the caller's deadline leaves the batch no time to start any edit: less than 15 seconds of it were left
   ///   when the tools took up the call, as after a warm-up of the solution that took most of the standalone primary's 55.
   /// </summary>
   public bool AllowsNoEdit => _beforeTheDeadline <= _call.SinceItBegan;

   /// <summary>Runs <paramref name="edit"/>, and counts how long it took toward the slowest edit of the batch.</summary>
   public async Task<T> Timed<T>(Func<Task<T>> edit)
   {
      var started = _call.SinceItBegan;
      try { return await edit().ConfigureAwait(false); }
      finally
      {
         var took = _call.SinceItBegan - started;
         if(took > _slowestEdit) _slowestEdit = took;
      }
   }

   /// <summary>The answer to a batch that <see cref="AllowsNoEdit"/>: nothing was attempted, why, and to send it again as it was.</summary>
   public string NoEditCanStart =>
      $"Cancelled: none of this batch's edits was attempted, and nothing was changed. Rider took up the call with {Seconds(_deadline.Within)} "
    + $"left of the time its caller waits, and a batch starts edits only until {Seconds(ForTheSlowestEditAndTheAnswer)} before then, to have time for its "
    + "slowest edit and its answer. The caller had spent the rest before Rider took the call up, as the standalone primary does when it opens the "
    + "solution first. Send the batch again as it was.";

   /// <summary>
   ///   Why the batch stopped starting edits, for its answer's last line, once <see cref="AllowsAnotherEdit"/> is false:
   ///   <paramref name="notAttempted"/> of its <paramref name="items"/> weren't.
   /// </summary>
   public string Stopped(int notAttempted, int items) =>
      $"The batch stopped after {Seconds(_stoppedAt!.Value)} of its {Seconds(Budget)} ({WhereTheBudgetComesFrom}), to answer before the MCP client "
    + $"gives up on the call; its slowest edit took {Seconds(_slowestEdit)}. {notAttempted} of its {items} items were not attempted: send them again, "
    + "as their sections give them.";

   string WhereTheBudgetComesFrom =>
      _setByTheEnvironment < _beforeTheDeadline
         ? $"set by {SecondsVariable} in Rider's environment"
         : $"{Seconds(ForTheSlowestEditAndTheAnswer)} before its caller gives up, {Seconds(_deadline.Within)} after Rider took up the call";

   static string Seconds(TimeSpan time) => $"{time.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s";
}
