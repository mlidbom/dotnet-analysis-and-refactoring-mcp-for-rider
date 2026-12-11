using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A batch, as a dry run, of the rename of <c>Shapes.Swatch.Tint</c>: a type nested in <c>Swatch</c>, declared in
///   <c>Shapes/Swatch.Tint.cs</c> and in the part <see cref="TheFixtureSourceGenerator"/> writes in <c>Swatch.Tint.g.cs</c>.
/// </summary>
/// <remarks>
///   Until 2026-12-11 a batch tracked such a type in whichever of its parts ReSharper listed first, as no file is named
///   <c>Tint.cs</c>. When that was the generated part, which has no path, the batch found it no more and renamed none of
///   seven such types in Cloyt: "The previously resolved symbol ... is no longer available to rename". The order is
///   ReSharper's, so this batch may preview the rename without the fix too.
/// </remarks>
public class When_previewing_a_batch_rename_of_a_nested_type_a_source_generator_adds_to(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly string _answer = sandbox.McpServer.CallTool("rename_symbol", new { dryRun = true, renames = new[] { new { symbolName = "Shapes.Swatch.Tint", newName = "Hue" } } });

   [XF] public void it_previews_the_rename() => _answer.Must().Contain("Would rename sealed class Shapes.Swatch.Tint to Hue");
}
