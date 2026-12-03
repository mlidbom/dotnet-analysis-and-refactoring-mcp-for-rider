using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   <c>AsyncLockTimeoutException</c>, of the fixture's Compze, used in 4 files, renamed for real to
///   <c>AsyncLockWaitTimedOutException</c>. A rename's work, apart from the disk sync before it and the save after it,
///   should grow with the files it changes, not with the solution: work that reads every file of the solution shows here.
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: a rename that failed fails every fact at once, rather than
///   each waiting for its own.
/// </remarks>
public class When_renaming_a_type_used_in_4_files(TheSandboxWithTheFixtureSolution sandbox)
{
   /// <summary>
   ///   About two and a half times the 0.8 s it took in the sandbox on 2026-12-03. With 7485887's check of the crefs a
   ///   rename leaves put back, which read every file of the solution, it took 4.9 s. Rider read each file in about a
   ///   millisecond here, where in Magnus's Rider, in ClaudeTooling, the same check made a rename take 116 s.
   /// </summary>
   const double SecondsItsWorkMayTake = 2;

   static Lazy<Observed>? _observed;

   readonly Observed _the = (_observed ??= new Lazy<Observed>(() => Observe(sandbox))).Value;

   [XF] public void the_answer_says_it_renamed_it() =>
      _the.Answer.Must().StartWith("Renamed class Compze.Internals.SystemCE.ThreadingCE.Async.AsyncLockTimeoutException to AsyncLockWaitTimedOutException.");

   [XF] public void its_work_takes_less_than_its_time_limit() => _the.Record.Must().Satisfy(it => it.Steps["work"] < SecondsItsWorkMayTake * 1000);

   sealed record Observed(string Answer, ToolCallRecord Record);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = "";
      var record = sandbox.RecordsOfTheCallsMadeBy(() => answer = sandbox.McpServer.CallTool("rename_symbol", new
                                                                                                            {
                                                                                                               symbolName = "Compze.Internals.SystemCE.ThreadingCE.Async.AsyncLockTimeoutException",
                                                                                                               newName = "AsyncLockWaitTimedOutException"
                                                                                                            }))
                          .Single();
      return new Observed(answer, record);
   }
}
