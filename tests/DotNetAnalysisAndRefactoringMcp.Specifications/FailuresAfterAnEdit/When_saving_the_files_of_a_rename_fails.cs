using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.FailuresAfterAnEdit;

/// <summary>
///   A rename of <c>Teapot.Pour</c> whose call's save of its files fails as it begins, after Rider has applied it. Until
///   2026-12-10 such a failure answered the call as the tool's error alone, and the agent read that the edit had failed,
///   though it had landed.
/// </summary>
/// <remarks>
///   The failing save is a fault a specification's call can ask for (<c>FaultsForSpecifications</c>): no Rider's log has
///   shown a save failing, and no way to make one fail is known. Rider saves the rename by itself all the same.
/// </remarks>
public class When_saving_the_files_of_a_rename_fails(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Teapot = "Shapes.Drawing/FailuresAfterAnEdit/Teapot.cs";

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_call_is_answered_without_an_error() => _the.Answer.Must().Satisfy(it => !it.IsError);

   [XF] public void the_answer_holds_the_renames_result() =>
      _the.Answer.Text.Must().Contain("Changed 1 file:\n  Shapes.Drawing\\FailuresAfterAnEdit\\Teapot.cs");

   [XF] public void the_answer_warns_that_rider_applied_the_edit_but_royder_couldnt_verify_the_files_on_disk() =>
      _the.Answer.Text.Must().Contain("WARNING: Rider applied this edit, but Royder couldn't verify that the files on disk hold it");

   [XF] public void the_warning_names_the_failure_of_the_save() =>
      _the.Answer.Text.Must().Contain("(ReSharper failed on saving this edit's files: InvalidOperationException:");

   [XF] public void the_warning_says_to_check_the_renamed_file_on_disk() =>
      _the.Answer.Text.Must().Contain("Check Shapes.Drawing\\FailuresAfterAnEdit\\Teapot.cs on disk before going on.");

   [XF] public void the_rename_lands() => _the.TeapotOnceItLanded.Must().Contain("public static int Serve()");

   sealed record Observed(ToolAnswer Answer, string TeapotOnceItLanded);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = sandbox.McpServer.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.FailuresAfterAnEdit.Teapot.Pour", newName = "Serve" },
                                                  new JsonObject { ["dev.magnus.royder/failTheSave"] = true });
      return new Observed(answer, sandbox.TextOnceItHolds(Teapot, "Serve"));
   }
}
