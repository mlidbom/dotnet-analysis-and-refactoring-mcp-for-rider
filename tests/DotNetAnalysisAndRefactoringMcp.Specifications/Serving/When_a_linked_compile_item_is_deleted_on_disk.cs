using System.Text.Json.Nodes;
using Compze.SystemBX;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving;

public class When_a_linked_compile_item_is_deleted_on_disk(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly SandboxMcpServer _server = sandbox.McpServer;
   readonly string _linked = sandbox.PathOf("Shared/StencilPattern.cs");
   readonly string _otherFile = sandbox.PathOf("Shapes/DrawingStencil.cs");

   [XF] public void only_the_first_read_warns_that_the_deleted_file_is_still_in_the_project_model() =>
      WhileTheLinkedFileIsDeleted(() =>
      {
         var first = ReadOtherFile();
         var later = ReadOtherFile();
         later.Must().Contain("DrawingStencil");
         later.Must().Satisfy(it => !it.ContainsOrdinal("StencilPattern.cs"));
         first.Must().Contain("StencilPattern.cs");
         first.Must().Contain("deleted on disk");
         first.Must().Contain("still in Rider's project model");
      });

   [XF] public void every_edit_is_refused_while_the_deleted_file_remains_in_the_project_model() =>
      WhileTheLinkedFileIsDeleted(() =>
      {
         var first = EditOtherFile();
         var stalled = _server.CallWithMeta("fix_usings", new { filePath = _otherFile }, new JsonObject
         {
            ["dev.magnus.royder/holdReloadSeconds"] = 20,
            ["dev.magnus.royder/answerWithinSeconds"] = 8
         });
         var later = EditOtherFile();
         stalled.Text.Must().Contain("Refused:").Contain("StencilPattern.cs").Contain("reload_projects").Contain("Shapes.csproj");
         later.Must().Contain("Refused:").Contain("StencilPattern.cs").Contain("reload_projects").Contain("Shapes.csproj");
         File.Exists(_linked).Must().BeFalse();
         first.Must().Contain("Refused:");
         first.Must().Contain("StencilPattern.cs");
         first.Must().Contain("deleted on disk");
         first.Must().Contain("still in Rider's project model");
      });

   [XF] public void overlapping_first_calls_warn_the_reader_and_refuse_the_edit() =>
      WhileTheLinkedFileIsDeleted(() =>
      {
         var read = Task.Run(ReadOtherFile);
         var edit = EditOtherFile();
         read.GetAwaiter().GetResult().Must().Contain("deleted on disk");
         edit.Must().Contain("Refused:");
         edit.Must().Contain("deleted on disk");
      });

   /// <summary>
   ///   The file watcher ignores Library. A tools swap collects unused documents in the backend. The first read
   ///   can then get a new document with the restored text while the project item still counts as missing.
   /// </summary>
   [XF] public void the_first_read_lists_the_restored_declaration_even_without_a_watcher_notification()
   {
      var file = sandbox.PathOf("Shared/Library/BrushPattern.cs");
      var original = File.ReadAllBytes(file);
      try
      {
         File.Delete(file);
         SymbolsOf(file).Must().Contain("deleted on disk");
         sandbox.DeployTheToolsAgain();
         ReadOtherFile();
         sandbox.ToolsAfterCollection();
      }
      finally
      {
         File.WriteAllBytes(file, original);
      }

      SymbolsOf(file).Must().Contain("class BrushPattern");
   }

   string SymbolsOf(string file) => _server.CallTool("list_symbols_in_file", new { filePath = file });
   string ReadOtherFile() => SymbolsOf(_otherFile);
   string EditOtherFile() => _server.CallTool("fix_usings", new { filePath = _otherFile });

   void WhileTheLinkedFileIsDeleted(Action check)
   {
      SymbolsOf(_linked).Must().Contain("class StencilPattern");
      var original = File.ReadAllBytes(_linked);
      try
      {
         _server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.Delete(_linked));
         check();
      }
      finally
      {
         _server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllBytes(_linked, original));
      }
   }
}
