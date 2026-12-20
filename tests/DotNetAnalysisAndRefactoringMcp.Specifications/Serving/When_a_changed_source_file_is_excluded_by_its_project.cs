using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving;

/// <summary>MSBuild deliberately excludes a script alongside files it includes in <c>Shapes.Drawing.csproj</c>.</summary>
public class When_a_changed_source_file_is_excluded_by_its_project(TheSandboxWithTheFixtureSolution sandbox)
{
   [XF] public void an_edit_proceeds_once_the_sproj_has_evaluated_the_change()
   {
      var server = sandbox.McpServer;
      var source = sandbox.PathOf("Shapes.Drawing/InkLevel.cs");
      var script = sandbox.PathOf("Shapes.Drawing/AfterMove/Script.cs");
      File.WriteAllText(source, "namespace Shapes.Drawing;\npublic class InkLevel\n{\n   public int Amount => 1;\n}\n");
      server.CallTool("list_symbols_in_file", new { filePath = source }).Must().Contain("Amount");
      server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(script, "var ink = new Shapes.Drawing.InkLevel().Amount;"));
      var answer = server.CallTool("rename_symbol", new { symbolName = "Shapes.Drawing.InkLevel.Amount", newName = "Remaining" });
      answer.Must().Contain("InkLevel.cs").NotContain("Refused:");
      File.ReadAllText(source).Must().Contain("int Remaining");
      File.ReadAllText(script).Must().Contain(".Amount");

      // A second reload would miss this deadline. The sproj has already excluded the script.
      var next = server.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.InkLevel.Remaining", newName = "Volume" },
                                     new JsonObject { ["dev.magnus.royder/holdReloadSeconds"] = 20, ["dev.magnus.royder/answerWithinSeconds"] = 8 });
      next.Text.Must().Contain("to Volume.");
      File.ReadAllText(source).Must().Contain("int Volume");
   }
}
