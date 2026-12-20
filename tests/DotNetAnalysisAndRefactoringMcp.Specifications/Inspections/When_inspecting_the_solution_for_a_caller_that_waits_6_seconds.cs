using System.Diagnostics;
using System.Text.Json.Nodes;
using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Inspections;

/// <summary>
///   An inspection of the whole solution whose caller gives up after 6 seconds, as the standalone primary gives a call
///   less than its 55 after a warm-up. The inspection stops before then, and answers what it inspected.
/// </summary>
/// <remarks>
///   Until 2026-12-11 an inspection went on for 100 s whatever its caller's deadline: one of 270 changed files went on
///   past the primary's 55 s, which answered that Rider hadn't answered, and its caller got none of the issues. The
///   fixture's inspection may finish within the 6 seconds: then it answers as finished.
/// </remarks>
public class When_inspecting_the_solution_for_a_caller_that_waits_6_seconds(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<(ToolAnswer Answer, TimeSpan AnsweredAfter)> Once = new();
   readonly (ToolAnswer Answer, TimeSpan AnsweredAfter) _the = Once.Result(() => Inspect(sandbox));

   [XF] public void it_answers_before_its_caller_gives_up() => _the.AnsweredAfter.Must().BeLessThan(TimeSpan.FromSeconds(6));

   [XF] public void with_the_issues_it_found_or_a_warning_if_it_could_not_check_any_files() =>
      _the.Answer.Must().Satisfy(it => !it.IsError && (it.Text.ContainsOrdinal(" issues at hint or above in ") ||
                                                      it.Text.ContainsOrdinal("WARNING:") && it.Text.ContainsOrdinal("get_diagnostics")));

   static (ToolAnswer, TimeSpan) Inspect(TheSandboxWithTheFixtureSolution sandbox)
   {
      var timer = Stopwatch.StartNew();
      var answer = sandbox.McpServer.CallWithMeta("inspect_code", new { minSeverity = "hint" }, new JsonObject { ["dev.magnus.royder/answerWithinSeconds"] = 6 });
      return (answer, timer.Elapsed);
   }
}
