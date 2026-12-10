using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.FailuresAfterAnEdit;

/// <summary>
///   A batch that renames <c>Toaster.Toast</c> and then <c>Toaster.Pop</c>, whose call's save of the first rename's files
///   fails as it begins, after Rider has applied it: nothing tells whether the files on disk hold it, so the batch
///   attempts no rename after it.
/// </summary>
/// <remarks>
///   The failing save is a fault a specification's call can ask for (<c>FaultsForSpecifications</c>), for each edit of
///   the call. Rider saves the first rename by itself all the same.
/// </remarks>
public class When_saving_the_files_of_a_batchs_first_rename_fails(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Toaster = "Shapes.Drawing/FailuresAfterAnEdit/Toaster.cs";
   const string TheFirstRename = "=== [1/2] Shapes.Drawing.FailuresAfterAnEdit.Toaster.Toast ===\n";
   const string TheSecondRename = "=== [2/2] Shapes.Drawing.FailuresAfterAnEdit.Toaster.Pop ===\n";

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_call_is_answered_without_an_error() => _the.Answer.Must().Satisfy(it => !it.IsError);

   [XF] public void the_first_rename_is_answered_with_its_result() =>
      _the.FirstRename.Must().Contain("Changed 1 file:\n  Shapes.Drawing\\FailuresAfterAnEdit\\Toaster.cs");

   [XF] public void the_first_renames_answer_warns_that_royder_couldnt_verify_the_files_on_disk() =>
      _the.FirstRename.Must().Contain("WARNING: Rider applied this edit, but Royder couldn't verify that the files on disk hold it");

   [XF] public void the_second_rename_is_not_attempted() =>
      _the.SecondRename.Must().Be("Not attempted: check the files reported by the earlier rename before continuing.");

   [XF] public void the_first_rename_lands_and_the_second_doesnt() =>
      _the.ToasterOnceTheFirstLanded.Must().Contain("public static int Brown()").Contain("public static int Pop()");

   /// <param name="Answer">The batch's answer.</param>
   /// <param name="FirstRename">The first rename's section of the answer, after its header.</param>
   /// <param name="SecondRename">The second rename's section of the answer, after its header.</param>
   /// <param name="ToasterOnceTheFirstLanded">Toaster.cs once it holds the first rename, or after 30 seconds.</param>
   sealed record Observed(ToolAnswer Answer, string FirstRename, string SecondRename, string ToasterOnceTheFirstLanded);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      object[] renames =
      [
         new { symbolName = "Shapes.Drawing.FailuresAfterAnEdit.Toaster.Toast", newName = "Brown" },
         new { symbolName = "Shapes.Drawing.FailuresAfterAnEdit.Toaster.Pop", newName = "Eject" }
      ];
      var answer = sandbox.McpServer.CallWithMeta("rename_symbol", new { renames }, new JsonObject { ["dev.magnus.royder/failTheSave"] = true });
      var second = answer.Text.Split(TheSecondRename);
      return new Observed(answer, second[0].Split(TheFirstRename)[^1].Trim(), second[^1].Trim(), sandbox.TextOnceItHolds(Toaster, "Brown"));
   }
}
