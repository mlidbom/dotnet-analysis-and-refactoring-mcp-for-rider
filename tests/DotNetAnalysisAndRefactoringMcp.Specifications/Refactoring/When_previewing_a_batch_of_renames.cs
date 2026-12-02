using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_previewing_a_batch_of_renames(TheSandboxWithTheFixtureSolution sandbox)
{
   [XF] public void it_previews_both_items_and_leaves_every_file_as_it_was()
   {
      var file = sandbox.PathOf("Shapes/Palette.cs");
      var original = File.ReadAllText(file);
      var renames = new[]
                    {
                       new { symbolName = "Shapes.Palette", newName = "Paintbox" },
                       new { symbolName = "Shapes.Palette.Count", newName = "ColorCount" }
                    };
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames, dryRun = true });
      answer.Must().Contain("Would rename sealed class Shapes.Palette to Paintbox").Contain("Would rename property Shapes.Palette.Count to ColorCount");
      File.ReadAllText(file).Must().Be(original);
      Directory.GetFiles(Path.GetDirectoryName(file)!, "Paintbox*.cs").Must().BeEmpty();
   }
}
