using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>A batch of 101 renames, one more than a batch takes, for the size of its answer.</summary>
public class When_a_batch_exceeds_the_rename_limit(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly TheSandboxWithTheFixtureSolution _sandbox = sandbox;

   [XF] public void it_refuses_the_whole_call_before_applying_the_first_rename()
   {
      var file = _sandbox.PathOf("Shapes/Palette.cs");
      var original = File.ReadAllText(file);
      var renames = Enumerable.Repeat(new { symbolName = "Shapes.Palette.Count", newName = "ColorCount" }, 101).ToArray();
      _sandbox.McpServer.CallTool("rename_symbol", new { renames }).Must().Contain("'renames' must be an array of 1 to 100 items. No renames were applied");
      File.ReadAllText(file).Must().Be(original);
   }
}
