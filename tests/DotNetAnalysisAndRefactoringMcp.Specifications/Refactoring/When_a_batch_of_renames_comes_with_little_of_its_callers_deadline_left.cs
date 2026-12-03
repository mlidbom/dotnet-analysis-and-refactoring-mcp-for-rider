using System.Text.Json.Nodes;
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
public class When_a_batch_of_renames_comes_with_little_of_its_callers_deadline_left(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Kettle = "Shapes.Drawing/UnfinishedEdits/Kettle.cs";

   static readonly RunOnce<(ToolAnswer Answer, string Kettle)> Once = new();
   readonly (ToolAnswer Answer, string Kettle) _the = Once.Result(() => Rename(sandbox));

   [XF] public void it_attempts_none_of_them() =>
      _the.Answer.Text.Split('\n').Where(it => it.StartsWith("Renamed ") || it.StartsWith("Not attempted")).ToArray()
          .Must().Satisfy(it => it.Length == 2 && it.All(answer => answer.StartsWith("Not attempted: the batch stopped to answer in time. Send it again as ")));

   [XF] public void the_answer_ends_saying_the_batch_had_no_time_to_start_an_edit() =>
      _the.Answer.Text.Split('\n').Last().Must().Satisfy(it => it.StartsWith("The batch stopped after ") && it.Contains(" of its 0 s, to answer before"));

   [XF] public void neither_lands() => _the.Kettle.Must().Satisfy(it => it.Contains("public sealed class Kettle") && it.Contains("public int Boil()"));

   static (ToolAnswer, string) Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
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
      return (answer, File.ReadAllText(sandbox.PathOf(Kettle)));
   }
}
