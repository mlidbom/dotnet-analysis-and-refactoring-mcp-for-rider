using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A Roslyn analyzer's quick-fix that adds a file to its project: <see cref="TheFixtureAnalyzer"/>'s, which adds a
///   lonely class's companion in a file of its own, as Compze.Teventive's Add the tevent class adds a tevent class. Rider
///   writes the file and adds it to the project, and changes no document. Until 2026-12-10, apply_quick_fix answered
///   such a fix with no files.
/// </summary>
/// <remarks>It changes files, so it applies the fix once, for every fact.</remarks>
public class When_applying_a_Roslyn_quick_fix_that_adds_a_file(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Lonely = "LonelyLighthouse";

   static readonly RunOnce<RoslynQuickFixAnswer> Once = new();

   readonly RoslynQuickFixAnswer _the = Once.Result(() => Observe(sandbox));

   [XF] public void it_lists_the_new_file_as_the_one_it_added() => _the.AddedFiles.Must().SequenceEqual([Lonely + "Companion.cs"]);

   [XF] public void it_lists_no_file_as_changed() => _the.ChangedFiles.Must().BeEmpty();

   [XF] public void it_lists_no_file_as_removed() => _the.RemovedFiles.Must().BeEmpty();

   [XF] public void the_new_file_holds_the_companion_class_on_disk() =>
      File.ReadAllText(sandbox.PathOf($"Shapes.Drawing/RoslynQuickFixes/{Lonely}Companion.cs")).Must().Contain($"public class {Lonely}Companion");

   static RoslynQuickFixAnswer Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var lonely = sandbox.PathOf($"Shapes.Drawing/RoslynQuickFixes/{Lonely}.cs");
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() =>
      {
         Directory.CreateDirectory(Path.GetDirectoryName(lonely)!);
         File.WriteAllText(lonely, $"namespace Shapes.Drawing.RoslynQuickFixes;\n\npublic class {Lonely}\n{{\n}}\n");
      });

      var className = (Line: 3, Column: "public class ".Length + 1);
      TheFixtureAnalyzer.WaitUntilRiderOffers(sandbox.McpServer, lonely, className, TheFixtureAnalyzer.AddTheCompanionOf(Lonely));
      return RoslynQuickFixAnswer.Of(sandbox.McpServer.CallTool("apply_quick_fix",
                                                                new
                                                                {
                                                                   filePath = lonely,
                                                                   line = className.Line,
                                                                   column = className.Column,
                                                                   fixId = TheFixtureAnalyzer.AddTheCompanionOf(Lonely)
                                                                }));
   }
}
