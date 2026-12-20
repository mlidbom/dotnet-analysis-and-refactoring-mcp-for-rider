using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   Deleting a file Rider has listed while the backend is paused reproduces the stale destination after
///   a branch switch. A real destination remains a collision even when the caller accepts code conflicts.
/// </summary>
public class When_a_type_rename_targets_a_file_Rider_has_seen(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly TheSandboxWithTheFixtureSolution _sandbox = sandbox;

   [XF] public async Task it_renames_the_file_when_the_destination_was_deleted_after_disk_sync()
   {
      var (source, destination) = Prepare("OldFolder", "NewFolder");
      var rename = Task.Run(() => _sandbox.McpServer.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.Renaming.OldFolder", newName = "NewFolder" },
                                                                  new JsonObject { ["dev.magnus.royder/holdTheMainThreadSeconds"] = 2 }));
      // Remove the destination while the backend is paused between the rescan and the edit.
      await Task.Delay(1000);
      File.Delete(destination);
      var answer = await rename;
      answer.Text.Must().Contain("NewFolder.cs, renamed from OldFolder.cs").NotContain("WARNING");
      File.Exists(source).Must().BeFalse();
      (await File.ReadAllTextAsync(destination)).Must().Contain("class NewFolder");
      _sandbox.McpServer.CallTool("list_symbols_in_file", new { filePath = destination }).Must().Contain("Value").NotContain("ExistingNewFolder");
   }

   [XF] public async Task the_next_rename_in_a_batch_follows_the_file()
   {
      var (source, destination) = Prepare("OldInk", "NewInk");
      var renames = new[]
      {
         new { symbolName = "Shapes.Drawing.Renaming.OldInk", newName = "NewInk" },
         new { symbolName = "Shapes.Drawing.Renaming.OldInk.Value", newName = "Shade" }
      };
      var rename = Task.Run(() => _sandbox.McpServer.CallWithMeta("rename_symbol", new { renames },
                                                                  new JsonObject { ["dev.magnus.royder/holdTheMainThreadSeconds"] = 1 }));
      // The first hold resolves the batch. Delete during the second, after the first item's disk sync.
      await Task.Delay(1700);
      File.Delete(destination);
      var answer = await rename;
      answer.Text.Must().Contain("NewInk.cs, renamed from OldInk.cs").Contain("to Shade.").NotContain("WARNING");
      File.Exists(source).Must().BeFalse();
      (await File.ReadAllTextAsync(destination)).Must().Contain("class NewInk").Contain("int Shade");
   }

   [XF] public void it_warns_and_leaves_an_existing_destination_untouched()
   {
      var (source, destination) = Prepare("BluePaint", "RedPaint");
      var answer = _sandbox.McpServer.CallTool("rename_symbol", new { symbolName = "Shapes.Drawing.Renaming.BluePaint", newName = "RedPaint", applyDespiteConflicts = true });
      answer.Must().Contain("WARNING: Rider didn't rename").Contain("BluePaint.cs to RedPaint.cs");
      File.ReadAllText(source).Must().Contain("class RedPaint");
      File.ReadAllText(destination).Must().Contain("class ExistingRedPaint");
   }

   (string Source, string Destination) Prepare(string oldName, string newName)
   {
      var source = _sandbox.PathOf($"Shapes.Drawing/Renaming/{oldName}.cs");
      var destination = _sandbox.PathOf($"Shapes.Drawing/Renaming/{newName}.cs");
      File.WriteAllText(source, $"namespace Shapes.Drawing.Renaming;\npublic class {oldName}\n{{\n   public int Value => 1;\n}}\n");
      File.WriteAllText(destination, $"namespace Shapes.Drawing.Renaming;\npublic class Existing{newName};\n");
      _sandbox.McpServer.CallTool("list_symbols_in_file", new { filePaths = new[] { source, destination } }).Must().Contain("Existing" + newName);
      return (source, destination);
   }
}
