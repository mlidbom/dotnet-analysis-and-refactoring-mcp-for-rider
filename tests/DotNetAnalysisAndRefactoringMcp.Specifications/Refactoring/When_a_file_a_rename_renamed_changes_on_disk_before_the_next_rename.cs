using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A batch renames <c>Lantern</c> to <c>Beacon</c>, and Rider renames its file with it; the file then changes on disk,
///   and a second rename renames its method <c>Glow</c>.
/// </summary>
/// <remarks>
///   On 2026-12-15, in the standalone primary's private Rider, a Codex aigent changed two files a batch had renamed with
///   their types, and every rename after was refused: "Rider's copy of these files differs from disk". The disk sync
///   asked the frontend to rescan them each second for 10 s, and Rider took in neither; only closing and opening the
///   worktree again did. The sandbox Rider takes the change in: the bug is in the backlog's Known bugs, unreproduced.
/// </remarks>
public class When_a_file_a_rename_renamed_changes_on_disk_before_the_next_rename(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<(string Answer, string Beacon)> Once = new();
   readonly (string Answer, string Beacon) _the = Once.Result(() => RenameChangeAndRenameAgain(sandbox));

   [XF] public void the_second_rename_is_not_refused() => _the.Answer.Must().Satisfy(it => !it.ContainsOrdinal("differs from disk"));

   [XF] public void it_renames_the_method_in_the_file_as_it_is_on_disk() =>
      _the.Beacon.Must().Contain("public int Shine() => 2;");

   static (string, string) RenameChangeAndRenameAgain(TheSandboxWithTheFixtureSolution sandbox)
   {
      sandbox.McpServer.CallTool("rename_symbol", new { renames = new[] { new { symbolName = "Shapes.Drawing.Renaming.Lantern", newName = "Beacon" } } });
      var beacon = sandbox.PathOf("Shapes.Drawing/Renaming/Beacon.cs");
      sandbox.McpServer.CallTool("get_file_errors", new { filePath = beacon }); // takes in the rename's own changes, so that the watcher's count rises at the next
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(beacon, File.ReadAllText(beacon).Replace("Glow() => 1;", "Glow() => 2;", StringComparison.Ordinal)));
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames = new[] { new { symbolName = "Shapes.Drawing.Renaming.Beacon.Glow", newName = "Shine" } } });
      return (answer, File.ReadAllText(beacon));
   }
}
