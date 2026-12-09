using System.Diagnostics;
using System.Text.Json.Nodes;
using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A batch of two renames whose caller has 12 seconds of its deadline left, as the standalone primary gives a call
///   after a warm-up that took most of its 55: less than the 15 seconds a batch leaves for an edit slower than every one
///   before it, and for the answer. Until 2026-12-03 a batch went on starting edits for 40 seconds whatever was left,
///   and answered after its caller had given up.
/// </summary>
/// <remarks>
///   On 2026-12-03 such a batch answered "The batch stopped after 3.2 s of its 0 s", after a disk sync of 3 s, which
///   told the agent neither why it had no time nor what to do. It is now cancelled at once, saying both.
/// </remarks>
public class When_a_batch_of_renames_comes_with_little_of_its_callers_deadline_left(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Kettle = "Shapes.Drawing/UnfinishedEdits/Kettle.cs";

   static readonly RunOnce<(ToolAnswer Answer, TimeSpan AnsweredAfter, string Kettle)> Once = new();
   readonly (ToolAnswer Answer, TimeSpan AnsweredAfter, string Kettle) _the = Once.Result(() => Rename(sandbox));

   [XF] public void it_is_answered_as_cancelled_with_none_of_its_edits_attempted() =>
      _the.Answer.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal("Cancelled: none of this batch's edits was attempted, and nothing was changed."));

   [XF] public void the_answers_meta_says_it_was_cancelled_before_it_began() =>
      _the.Answer.MetaOf("dev.magnus.royder/unfinishedEdit").Must().Be("cancelledBeforeItBegan");

   [XF] public void the_answer_says_how_much_of_the_callers_deadline_was_left() =>
      _the.Answer.Text.Must().Contain("Rider took up the call with 12 s left of the time its caller waits");

   [XF] public void the_answer_says_to_send_the_batch_again_as_it_was() => _the.Answer.Text.Must().EndWith("Send the batch again as it was.");

   [XF] public void it_answers_within_a_second() => _the.AnsweredAfter.Must().BeLessThan(TimeSpan.FromSeconds(1));

   [XF] public void neither_lands() => _the.Kettle.Must().Satisfy(it => it.ContainsOrdinal("public sealed class Kettle") && it.ContainsOrdinal("public int Boil()"));

   static (ToolAnswer, TimeSpan, string) Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var timer = Stopwatch.StartNew();
      var answer = sandbox.McpServer.CallWithMeta("rename_symbol",
                                                  new
                                                  {
                                                     renames = new[]
                                                     {
                                                        new { symbolName = "Shapes.Drawing.UnfinishedEdits.Kettle", newName = "Urn" },
                                                        new { symbolName = "Shapes.Drawing.UnfinishedEdits.Kettle.Boil", newName = "Simmer" }
                                                     }
                                                  },
                                                  new JsonObject { ["dev.magnus.royder/answerWithinSeconds"] = 12 });
      return (answer, timer.Elapsed, File.ReadAllText(sandbox.PathOf(Kettle)));
   }
}
