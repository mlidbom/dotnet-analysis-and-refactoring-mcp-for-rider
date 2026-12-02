using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_previewing_a_batch_of_renames(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly TheSandboxWithTheFixtureSolution _sandbox = sandbox;

   [XF] public void the_call_previews_both_items_and_leaves_the_type_and_its_file_as_they_were()
   {
      var file = _sandbox.PathOf("Shapes/Palette.cs");
      var original = File.ReadAllText(file);
      object[] renames =
      [
         new { symbolName = "Shapes.Palette", newName = "Paintbox", dryRun = false },
         new { symbolName = "Shapes.Palette.Count", newName = "ColorCount" }
      ];
      var answer = _sandbox.McpServer.CallTool("rename_symbol", new { renames, dryRun = true });
      answer.Must().Contain("Would rename sealed class Shapes.Palette to Paintbox").Contain("Would rename property Shapes.Palette.Count to ColorCount");
      File.ReadAllText(file).Must().Be(original);
      Directory.GetFiles(Path.GetDirectoryName(file)!, "Paintbox*.cs").Must().BeEmpty();
   }
}
