using System.Diagnostics;
using System.Text.Json.Nodes;
using Compze.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.UnfinishedEdits;

/// <summary>
///   A rename of <c>Kettle.Boil</c>, whose caller's deadline is 4 seconds, while a dry run holds Rider's main thread for 8: an
///   edit Rider can't begin until after its caller has given up. Until 2026-12-03 it would have begun, and landed, once
///   the main thread was free, after its call had timed out.
/// </summary>
/// <remarks>
///   The dry run holds the main thread as its work begins there, a fault a specification's call can ask for
///   (<c>FaultsForSpecifications</c>), as Rider's frontend held it on 2026-12-02. A method rename queues the edit itself.
///   A type rename would wait first for the main thread to send a rescan of the destination folder.
/// </remarks>
public class When_Rider_cannot_begin_an_edit_before_the_callers_deadline(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Kettle = "Shapes.Drawing/UnfinishedEdits/Kettle.cs";
   const int CallersDeadlineSeconds = 4;

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_edit_is_answered_as_cancelled_before_it_began() =>
      _the.Answer.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal("Cancelled: Rider hadn't begun this edit"));

   [XF] public void the_answer_says_that_nothing_was_changed() => _the.Answer.Text.Must().Contain("nothing was changed");

   [XF] public void the_answers_meta_says_it_was_cancelled_before_it_began() =>
      _the.Answer.MetaOf("dev.magnus.royder/unfinishedEdit").Must().Be("cancelledBeforeItBegan");

   [XF] public void the_answer_comes_before_the_callers_deadline() => _the.AnsweredAfter.Must().BeLessThan(TimeSpan.FromSeconds(CallersDeadlineSeconds));

   [XF] public void the_edit_never_lands_once_the_main_thread_is_free() => _the.KettleOnceTheMainThreadWasFree.Must().Contain("public int Boil()");

   sealed record Observed(ToolAnswer Answer, TimeSpan AnsweredAfter, string KettleOnceTheMainThreadWasFree);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var holding = Task.Run(() => sandbox.McpServer.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.UnfinishedEdits.Stove", newName = "Hob", dryRun = true },
                                                                  new JsonObject { ["dev.magnus.royder/holdTheMainThreadSeconds"] = 8 }));
      // The dry run can spend 1.1 s waiting for indexing after a reload before it starts holding the main thread.
      Thread.Sleep(TimeSpan.FromSeconds(3));
      var timer = Stopwatch.StartNew();
      var answer = sandbox.McpServer.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.UnfinishedEdits.Kettle.Boil", newName = "Bubble" },
                                                  new JsonObject { ["dev.magnus.royder/answerWithinSeconds"] = CallersDeadlineSeconds });
      var answeredAfter = timer.Elapsed;
      holding.GetAwaiter().GetResult();
      // What still waited for the main thread has had it by then.
      Thread.Sleep(TimeSpan.FromSeconds(2));
      return new Observed(answer, answeredAfter, File.ReadAllText(sandbox.PathOf(Kettle)));
   }
}
