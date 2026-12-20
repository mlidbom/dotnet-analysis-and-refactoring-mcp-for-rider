using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving;

public class When_a_rename_follows_files_moved_on_disk(TheSandboxWithTheFixtureSolution sandbox)
{
   [XF] public void it_changes_the_interface_and_the_moved_implementation_and_caller_even_after_a_read()
   {
      var server = sandbox.McpServer;
      var destination = sandbox.PathOf("Shapes.Drawing/AfterMove");
      Directory.CreateDirectory(destination);
      var implementation = Path.Combine(destination, "Printer.cs");
      var caller = Path.Combine(destination, "Poster.cs");
      const string member = "Shapes.Drawing.BeforeMove.IPrinter.Print";
      server.CallTool("find_usages", new { symbolName = member }).Must().Contain("Poster.cs");
      server.ChangeOnDiskAndWaitForTheFileWatcher(() =>
      {
         File.Move(sandbox.PathOf("Shapes.Drawing/BeforeMove/Printer.cs"), implementation);
         File.Move(sandbox.PathOf("Shapes.Drawing/BeforeMove/Poster.cs"), caller);
      });
      server.CallTool("find_usages", new { symbolName = member });
      var answer = server.CallTool("rename_symbol", new { renames = new[] { new { symbolName = member, newName = "Publish" } } });
      answer.Must().Contain("IPrinter.cs").Contain("AfterMove\\Printer.cs").Contain("AfterMove\\Poster.cs");
      File.ReadAllText(sandbox.PathOf("Shapes.Drawing/BeforeMove/IPrinter.cs")).Must().Contain("void Publish()");
      File.ReadAllText(implementation).Must().Contain("void Publish()");
      File.ReadAllText(caller).Must().Contain("printer.Publish()");
   }
}
