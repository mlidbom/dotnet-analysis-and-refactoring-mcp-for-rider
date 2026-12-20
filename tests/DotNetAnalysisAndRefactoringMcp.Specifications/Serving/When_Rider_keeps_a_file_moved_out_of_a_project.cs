using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving;

/// <summary>
///   Both paths are outside the sproj. Only a new evaluation of <c>Shapes.csproj</c> can replace
///   the deleted link with the new one. The read has already waited for the deletion.
/// </summary>
public class When_Rider_keeps_a_file_moved_out_of_a_project(TheSandboxWithTheFixtureSolution sandbox)
{
   [XF] public void the_next_edit_reloads_the_sproj_and_renames_the_property_in_the_new_file()
   {
      var first = sandbox.PathOf("Shared/FirstStamp.cs");
      var second = sandbox.PathOf("Shared/SecondStamp.cs");
      var server = sandbox.McpServer;
      server.CallTool("list_symbols_in_file", new { filePath = first }).Must().Contain("class Stamp");
      server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.Move(first, second));
      var read = server.CallTool("list_symbols_in_file", new { filePath = sandbox.PathOf("Shapes/DrawingStencil.cs") });
      read.Must().Contain("FirstStamp.cs").Contain("deleted on disk");
      var answer = server.CallTool("rename_symbol", new { symbolName = "Shapes.Stamp.Size", newName = "Width" });
      answer.Must().Contain("SecondStamp.cs").NotContain("Refused:");
      File.ReadAllText(second).Must().Contain("public int Width");
      File.Exists(first).Must().BeFalse();
   }
}
