using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Threading;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.Util;
using JetBrains.Util.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.ToolCallRecords;

/// <summary>
///   The record of one <see cref="ToolCall"/>, which <see cref="ToolCallRecordFile"/> keeps, to tell where calls' time
///   goes: when it began, its solution and tool, how many files its arguments named, how long it took in all and in
///   each <see cref="ToolCallStep"/>, and whether it answered with an error. Not its arguments, for their size and their
///   content.
/// </summary>
/// <remarks>
///   Each edit of an <see cref="IMcpEditBatchTool"/>'s batch runs as a call of its own, and has a record of its own,
///   which names the batch's by its id; the batch's record counts them.
/// </remarks>
sealed class ToolCallRecord
{
   static readonly ILogger Log = Logger.GetLogger<ToolCallRecord>();

   readonly DateTime _began = DateTime.UtcNow;
   readonly Stopwatch _sinceItBegan = Stopwatch.StartNew();
   readonly string _id = Guid.NewGuid().ToString("N");
   readonly string _solution;
   readonly string _tool;
   readonly ToolCallRecord _batch;
   readonly int _edit;

   /// <summary>
   ///   What the call measures as it goes. Shared between threads: a call that timed out is recorded while its work goes
   ///   on, until it notices.
   /// </summary>
   readonly IThreadShared<Measured> _measured = ThreadShared.New(new Measured());

   /// <summary>
   ///   The record of a call of the tool named <paramref name="tool"/> on the solution file <paramref name="solution"/>,
   ///   which begins now. With <paramref name="batch"/>, the record of a batch of edits, it is the record of that batch's
   ///   edit number <paramref name="edit"/>, from 1; with null, of a call that is no batch's edit.
   /// </summary>
   ToolCallRecord(string solution, string tool, ToolCallRecord batch, int edit)
   {
      _solution = solution;
      _tool = tool;
      _batch = batch;
      _edit = edit;
   }

   /// <summary>The record of a call of <paramref name="tool"/> on <paramref name="solution"/>, which begins now.</summary>
   public static ToolCallRecord OfACall(IMcpSolution solution, IMcpTool tool) => new(solution.FilePath, tool.Name, null, 0);

   /// <summary>The record of the next edit of the batch this is the record of, which begins now.</summary>
   public ToolCallRecord OfItsNextEdit() => new(_solution, _tool, this, _measured.Locked(it => ++it.Edits));

   /// <summary>
   ///   Runs <paramref name="call"/>, the call this is the record of, and appends the record once it ends: with its total
   ///   time, and as an error if it threw.
   /// </summary>
   public async Task<TAnswer> Records<TAnswer>(Func<Task<TAnswer>> call)
   {
      try
      {
         return await call().ConfigureAwait(false);
      }
      catch
      {
         _measured.Locked(it => it.Error = true);
         throw;
      }
      finally
      {
         Append();
      }
   }

   /// <summary>
   ///   How long ago the call began: the call's one clock, by which its total is recorded and a
   ///   <see cref="BatchTimeBudget"/> stops a batch of edits.
   /// </summary>
   public TimeSpan SinceItBegan => _sinceItBegan.Elapsed;

   /// <summary>Notes how many files the call's arguments name.</summary>
   public void NamesFiles(int count) => _measured.Locked(it => it.Files = count);

   /// <summary>Runs <paramref name="step"/>, adding the time it takes to the step's.</summary>
   public T Timed<T>(ToolCallStep step, Func<T> run)
   {
      var timing = Stopwatch.StartNew();
      try
      {
         return run();
      }
      finally
      {
         Took(step, timing.Elapsed);
      }
   }

   /// <summary>Runs <paramref name="step"/>, adding the time it takes, awaits included, to the step's.</summary>
   public async Task<T> TimedAsync<T>(ToolCallStep step, Func<Task<T>> run)
   {
      var timing = Stopwatch.StartNew();
      try
      {
         return await run().ConfigureAwait(false);
      }
      finally
      {
         Took(step, timing.Elapsed);
      }
   }

   /// <summary>Runs <paramref name="step"/>, which answers nothing, adding the time it takes, awaits included, to the step's.</summary>
   public async Task TimedAsync(ToolCallStep step, Func<Task> run)
   {
      var timing = Stopwatch.StartNew();
      try
      {
         await run().ConfigureAwait(false);
      }
      finally
      {
         Took(step, timing.Elapsed);
      }
   }

   /// <summary>
   ///   Notes the call's <paramref name="answer"/>, an error if it is one, and returns it: what a tool answers before the
   ///   call adds its notes, which turn an answer into text.
   /// </summary>
   public object Answered(object answer)
   {
      if(IsAnError(answer)) _measured.Locked(it => it.Error = true);
      return answer;
   }

   public void Took(ToolCallStep step, TimeSpan time) => _measured.Locked(it => it.Took(step, time));

   /// <summary>
   ///   Whether <paramref name="answer"/> is an error, as the tools answer one: an object with an <c>error</c>, such as
   ///   <c>new { error = "..." }</c>. A batch's text holds its items' errors, which don't make the batch one.
   /// </summary>
   static bool IsAnError(object answer) =>
      answer switch
      {
         null or string => false,
         JObject json   => json["error"] != null,
         _              => answer.GetType().GetProperty("error")?.GetValue(answer) != null
      };

   /// <summary>Appends the record. One that fails is logged: the call it records answers all the same.</summary>
   void Append()
   {
      try
      {
         ToolCallRecordFile.Append(Json());
      }
#pragma warning disable CA1031 //review: the guard around a call's record, which Records appends in a finally: a failure must take neither the call's answer nor its exception, and nothing waits for the record, so the failure goes to the log.
      catch(Exception exception)
      {
         // As text: an exception kept keeps loaded every tools build its stack trace runs through.
         Log.Warn($"DotNetAnalysisAndRefactoringMcp: the record of a call of '{_tool}' wasn't appended: {exception}");
      }
#pragma warning restore CA1031
   }

   /// <summary>The record as one line of JSON: the shape the development tools' <c>ToolCallRecord</c> reads.</summary>
   string Json() =>
      _measured.Locked(it =>
      {
         var json = new JObject
                    {
                       ["time"] = _began.ToString("o", CultureInfo.InvariantCulture),
                       ["solution"] = _solution,
                       ["tool"] = _tool,
                       ["id"] = _id,
                       ["files"] = it.Files,
                       ["totalMs"] = Milliseconds(SinceItBegan),
                       ["steps"] = new JObject(it.Steps.OrderBy(step => step.Key).Select(step => new JProperty(NameOf(step.Key), Milliseconds(step.Value)))),
                       ["error"] = it.Error
                    };
         if(_batch != null)
         {
            json["batch"] = _batch._id;
            json["edit"] = _edit;
         }

         if(it.Edits > 0) json["edits"] = it.Edits;
         return json.ToString(Formatting.None);
      });

   static double Milliseconds(TimeSpan time) => Math.Round(time.TotalMilliseconds, 1);

   /// <summary>A step's name in the record: <see cref="ToolCallStep.DiskSync"/> is <c>diskSync</c>.</summary>
   static string NameOf(ToolCallStep step)
   {
      var name = step.ToString();
      return char.ToLowerInvariant(name[0]) + name.Substring(1);
   }

   /// <summary>What a call measures as it goes.</summary>
   sealed class Measured
   {
      public int Files;
      public bool Error;

      /// <summary>How many edits of the batch began: each one's record names the batch's.</summary>
      public int Edits;

      public readonly Dictionary<ToolCallStep, TimeSpan> Steps = new();

      /// <summary>Adds <paramref name="time"/> to <paramref name="step"/>'s: the save is timed both before the work and after it.</summary>
      public void Took(ToolCallStep step, TimeSpan time) => Steps[step] = Steps.TryGetValue(step, out var before) ? before + time : time;
   }
}
