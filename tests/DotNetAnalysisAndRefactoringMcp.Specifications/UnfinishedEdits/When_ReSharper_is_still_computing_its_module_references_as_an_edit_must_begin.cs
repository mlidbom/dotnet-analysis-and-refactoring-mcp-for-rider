using System.Diagnostics;
using System.Text.Json.Nodes;
using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.UnfinishedEdits;

/// <summary>
///   A rename of <c>Kettle</c>, whose caller's deadline is 12 seconds, while ReSharper's module references take 20 to
///   compute before it: it isn't ready by the time it must begin, 7 s after the call began, 5 s before the deadline.
/// </summary>
/// <remarks>
///   On 2026-12-03 the first rename in a solution just opened in a new profile spent about 30 s on Rider's main thread
///   with ReSharper computing its module references, and ran past its caller's deadline, with nothing to stop it. They
///   are now computed before the edit begins, where the call can still cancel it. The sandbox has them computed long
///   before a specification runs, so the call holds their computing for 20 s, a fault a specification's call can ask for
///   (<c>FaultsForSpecifications</c>).
/// </remarks>
public class When_ReSharper_is_still_computing_its_module_references_as_an_edit_must_begin(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Kettle = "Shapes.Drawing/UnfinishedEdits/Kettle.cs";
   const int CallersDeadlineSeconds = 12;

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_edit_is_answered_as_cancelled_before_it_began() =>
      _the.Answer.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal("Cancelled: Rider wasn't ready to begin this call's edit"));

   [XF] public void the_answer_says_that_nothing_was_changed() => _the.Answer.Text.Must().Contain("nothing was changed");

   [XF] public void the_answer_says_rider_was_still_computing_the_module_references() =>
      _the.Answer.Text.Must().Contain("Rider was still computing the references between the solution's modules");

   [XF] public void the_answers_meta_says_it_was_cancelled_before_it_began() =>
      _the.Answer.MetaOf("dev.magnus.royder/unfinishedEdit").Must().Be("cancelledBeforeItBegan");

   [XF] public void the_answer_comes_by_the_time_the_edit_must_begin_5_seconds_before_the_callers_deadline() =>
      _the.AnsweredAfter.Must().BeLessThan(TimeSpan.FromSeconds(CallersDeadlineSeconds - 5));

   [XF] public void the_edit_never_lands() => _the.KettleAfterTheHold.Must().Contain("public sealed class Kettle");

   sealed record Observed(ToolAnswer Answer, TimeSpan AnsweredAfter, string KettleAfterTheHold);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var timer = Stopwatch.StartNew();
      var answer = sandbox.McpServer.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.UnfinishedEdits.Kettle", newName = "Samovar" },
                                                  new JsonObject
                                                  {
                                                     ["dev.magnus.royder/answerWithinSeconds"] = CallersDeadlineSeconds,
                                                     ["dev.magnus.royder/holdTheModuleReferencesSeconds"] = 20
                                                  });
      var answeredAfter = timer.Elapsed;
      // The call ended its lifetime as it answered, which ends the hold: had the edit gone on, it would have landed by now.
      Thread.Sleep(TimeSpan.FromSeconds(3));
      return new Observed(answer, answeredAfter, File.ReadAllText(sandbox.PathOf(Kettle)));
   }
}
