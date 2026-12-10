using System.Text.Json.Nodes;
using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A quick-fix found in one file that changes another: ReSharper's Make public, at a call of a private method declared
///   in another file. A Roslyn analyzer's fix can do the same, such as one that adds a line to another file. Until
///   2026-12-10, apply_quick_fix compared the text of the file it was asked about alone, and answered such a fix with no
///   changed files.
/// </summary>
/// <remarks>It changes files, so it applies the fix once, for every fact.</remarks>
public class When_applying_a_quick_fix_that_changes_another_file(TheSandboxWithTheFixtureSolution sandbox)
{
   const string CallingLine = "  public void Break() => new Vault().Open();";

   static readonly RunOnce<(string[] ChangedFiles, string OtherFile)> Once = new();

   readonly (string[] ChangedFiles, string OtherFile) _the = Once.Result(() => Observe(sandbox));

   [XF] public void it_lists_the_other_file_as_the_one_it_changed() => _the.ChangedFiles.Select(it => Path.GetFileName(it)).Must().SequenceEqual(["Vault.cs"]);

   [XF] public void the_other_file_holds_the_fix_on_disk() => _the.OtherFile.Must().Contain("public void Open()");

   static (string[] ChangedFiles, string OtherFile) Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var vault = sandbox.PathOf("Shapes.Drawing/QuickFixes/Vault.cs");
      var burglar = sandbox.PathOf("Shapes.Drawing/QuickFixes/Burglar.cs");
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() =>
      {
         Directory.CreateDirectory(Path.GetDirectoryName(vault)!);
         File.WriteAllText(vault, Source("Vault", "  void Open() { }"));
         File.WriteAllText(burglar, Source("Burglar", CallingLine));
      });

      var answer = sandbox.McpServer.CallTool("apply_quick_fix",
                                              new
                                              {
                                                 filePath = burglar,
                                                 line = 5,
                                                 column = CallingLine.IndexOfOrdinal("Open") + 1,
                                                 fixId = "MakePublicFix"
                                              });
      var changedFiles = JsonNode.Parse(answer)!["changedFiles"]!.AsArray().Select(it => (string)it!).ToArray();
      return (changedFiles, File.ReadAllText(vault));
   }

   static string Source(string type, string member) => $"namespace Shapes.Drawing.QuickFixes;\n\npublic class {type}\n{{\n{member}\n}}\n";
}
