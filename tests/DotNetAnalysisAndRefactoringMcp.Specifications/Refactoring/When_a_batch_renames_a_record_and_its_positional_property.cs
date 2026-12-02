using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_a_batch_renames_a_record_and_its_positional_property(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly TheSandboxWithTheFixtureSolution _sandbox = sandbox;

   [XF] public void the_named_property_and_its_uses_are_renamed_in_the_records_new_file()
   {
      const string record = "Shapes.Drawing.Renaming.Scale";
      object[] renames =
      [
         new { symbolName = record, newName = "Multiplier" },
         new { symbolName = record + ".Factor", kind = "property", newName = "Ratio" },
         new { symbolName = record + ".Factor", kind = "property", newName = "Coefficient" }
      ];
      var answer = _sandbox.McpServer.CallTool("rename_symbol", new { renames });
      answer.Must().Contain("to Ratio.\nChanged 1 file:").Contain("to Coefficient.\nChanged 1 file:");
      File.ReadAllText(_sandbox.PathOf("Shapes.Drawing/Renaming/Multiplier.cs")).Must()
          .Contain("record Multiplier(int Coefficient)").Contain("=> Coefficient * number");
   }
}
