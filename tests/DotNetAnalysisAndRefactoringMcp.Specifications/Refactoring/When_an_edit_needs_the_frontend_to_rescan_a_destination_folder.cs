using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_an_edit_needs_the_frontend_to_rescan_a_destination_folder(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly TheSandboxWithTheFixtureSolution _sandbox = sandbox;

   [XF] public void a_rename_waits_for_the_destination_folder_even_when_no_file_is_named() =>
      VerifyRescan("InkPot", "rename_symbol", new { symbolName = "Shapes.Drawing.Renaming.InkPot", newName = "Cartridge" });

   [XF] public void a_move_waits_for_the_destination_folder_before_changing_the_namespace() =>
      VerifyRescan("Palette", "move_type_to_namespace", new { symbolName = "Shapes.Drawing.Renaming.Palette", newNamespace = "Shapes.Drawing.Colour" });

   void VerifyRescan(string type, string tool, object arguments)
   {
      var source = _sandbox.PathOf($"Shapes.Drawing/Renaming/{type}.cs");
      var original = $"namespace Shapes.Drawing.Renaming;\npublic class {type};\n";
      File.WriteAllText(source, original);
      _sandbox.McpServer.CallTool("list_symbols_in_file", new { filePath = source }).Must().Contain(type);
      _sandbox.McpServer.CallTool("get_file_errors", new { filePath = source });
      var answer = _sandbox.McpServer.CallWithMeta(tool, arguments, new JsonObject
      {
         ["dev.magnus.royder/holdRescanAnswersSeconds"] = 20,
         ["dev.magnus.royder/answerWithinSeconds"] = 8
      });
      answer.Text.Must().Contain("nothing was changed").Contain("rescanning destination folders");
      File.ReadAllText(source).Must().Be(original);
   }
}
