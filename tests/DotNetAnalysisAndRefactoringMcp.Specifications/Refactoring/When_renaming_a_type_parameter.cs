using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   <c>Stacking</c>'s type parameter <c>TShape</c>, renamed for real to <c>TPiece</c>, by the position of its
///   declaration, after a dry run of the same rename. Its doc comments name it with <c>&lt;typeparamref&gt;</c> tags, as
///   Compze's <c>TeventApplyingPart</c> did, whose type parameters a rename after a dry run left the tags of stale on
///   2026-11-18.
/// </summary>
/// <remarks>
///   It changes a file, so it renames once, for every fact. It passes without the tools' <c>EditTransaction</c>'s
///   rebuild of the trees a dry run rolled back, too: what made Compze's file lose its doc comments' references is
///   unknown, and the fix was checked by replaying the renames on that file, as it was then, in the sandbox.
/// </remarks>
public class When_renaming_a_type_parameter(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_rename_is_applied() => _the.Answer.Must().StartWith("Renamed type parameter Shapes.Drawing.Renaming.Stacking.TShape to TPiece.\nChanged 1 file:\n  Shapes.Drawing\\Renaming\\Stacking.cs");
   [XF] public void its_uses_in_code_are_renamed() => _the.Text.Must().Satisfy(it => it.ContainsOrdinal("where TPiece : class, IShape") && it.ContainsOrdinal("Put(TPiece shape)"));
   [XF] public void the_typeparamref_tags_to_it_are_renamed() => _the.Text.Must().Satisfy(it => !it.ContainsOrdinal("\"TShape\"") && it.ContainsOrdinal("<typeparamref name=\"TPiece\"/>"));

   sealed record Observed(string Answer, string Text);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      const string file = "Shapes.Drawing/Renaming/Stacking.cs";
      sandbox.McpServer.CallTool("rename_symbol", new { filePath = file, line = 5, column = 40, newName = "TPiece", dryRun = true });
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { filePath = file, line = 5, column = 40, newName = "TPiece" });
      return new Observed(answer, File.ReadAllText(sandbox.PathOf(file)));
   }
}
