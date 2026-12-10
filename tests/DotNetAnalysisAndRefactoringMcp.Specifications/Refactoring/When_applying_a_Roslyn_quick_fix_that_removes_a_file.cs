using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A Roslyn analyzer's quick-fix that removes a file from its project: <see cref="TheFixtureAnalyzer"/>'s, which removes
///   the file of a redundant class. Rider deletes the file and removes it from the project, and changes no document.
///   Until 2026-12-10, apply_quick_fix answered such a fix with no files.
/// </summary>
/// <remarks>It changes files, so it applies the fix once, for every fact.</remarks>
public class When_applying_a_Roslyn_quick_fix_that_removes_a_file(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Redundant = "RedundantLantern";

   static readonly RunOnce<RoslynQuickFixAnswer> Once = new();

   readonly RoslynQuickFixAnswer _the = Once.Result(() => Observe(sandbox));

   [XF] public void it_lists_the_file_as_the_one_it_removed() => _the.RemovedFiles.Must().SequenceEqual([Redundant + ".cs"]);

   [XF] public void it_lists_no_file_as_changed() => _the.ChangedFiles.Must().BeEmpty();

   [XF] public void it_lists_no_file_as_added() => _the.AddedFiles.Must().BeEmpty();

   [XF] public void the_file_is_gone_from_disk() => File.Exists(sandbox.PathOf($"Shapes.Drawing/RoslynQuickFixes/{Redundant}.cs")).Must().BeFalse();

   static RoslynQuickFixAnswer Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var redundant = sandbox.PathOf($"Shapes.Drawing/RoslynQuickFixes/{Redundant}.cs");
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() =>
      {
         Directory.CreateDirectory(Path.GetDirectoryName(redundant)!);
         File.WriteAllText(redundant, $"namespace Shapes.Drawing.RoslynQuickFixes;\n\npublic class {Redundant}\n{{\n}}\n");
      });

      var className = (Line: 3, Column: "public class ".Length + 1);
      TheFixtureAnalyzer.WaitUntilRiderOffers(sandbox.McpServer, redundant, className, TheFixtureAnalyzer.RemoveTheFileOf(Redundant));
      return RoslynQuickFixAnswer.Of(sandbox.McpServer.CallTool("apply_quick_fix",
                                                                new
                                                                {
                                                                   filePath = redundant,
                                                                   line = className.Line,
                                                                   column = className.Column,
                                                                   fixId = TheFixtureAnalyzer.RemoveTheFileOf(Redundant)
                                                                }));
   }
}
