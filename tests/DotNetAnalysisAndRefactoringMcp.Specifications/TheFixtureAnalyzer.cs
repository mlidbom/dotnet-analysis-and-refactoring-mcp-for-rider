using System.Diagnostics;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

namespace DotNetAnalysisAndRefactoringMcp.Specifications;

/// <summary>
///   The Shapes.Drawing project's Roslyn analyzer, built from <c>tests/DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer</c>,
///   with its quick-fixes: a class whose name begins with <c>Lonely</c> gets a fix that adds its companion class in a file
///   of its own, and one whose name begins with <c>Redundant</c> a fix that removes its file. The fixture solution
///   declares neither: a specification writes the class it needs.
/// </summary>
static class TheFixtureAnalyzer
{
   /// <summary>Its DLL, which the specifications' output folder has, as they reference its project.</summary>
   public const string AssemblyFileName = "DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer.dll";

   /// <summary>The DLL of its quick-fixes, built from <c>tests/DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer.CodeFixes</c>.</summary>
   public const string CodeFixesAssemblyFileName = "DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer.CodeFixes.dll";

   /// <summary>The text of the quick-fix that adds the companion of the class <paramref name="lonelyClass" />.</summary>
   public static string AddTheCompanionOf(string lonelyClass) => $"Add the class '{lonelyClass}Companion' in a file of its own";

   /// <summary>The text of the quick-fix that removes the file of the class <paramref name="redundantClass" />.</summary>
   public static string RemoveTheFileOf(string redundantClass) => $"Remove the file of '{redundantClass}'";

   /// <summary>
   ///   Returns once Rider offers the quick-fix <paramref name="fixText"/> at <paramref name="position"/> of
   ///   <paramref name="file"/>, a file just written.
   /// </summary>
   /// <remarks>
   ///   Rider's Roslyn worker analyzes a new file some time after ReSharper has it, and until then no tool finds the
   ///   analyzer's diagnostic there: in a run of every specification on 2026-12-10, apply_quick_fix right after the file
   ///   was written found no fix. An agent's call comes seconds after it writes a file; a specification's, at once.
   /// </remarks>
   public static void WaitUntilRiderOffers(SandboxMcpServer server, string file, (int Line, int Column) position, string fixText)
   {
      var waiting = Stopwatch.StartNew();
      while(!server.CallTool("list_quick_fixes", new { filePath = file, line = position.Line, column = position.Column }).Contains(fixText, StringComparison.Ordinal))
      {
         if(waiting.Elapsed > TimeSpan.FromSeconds(30))
            throw new TimeoutException($"Rider didn't offer \"{fixText}\" in {file} within 30 s");
         Thread.Sleep(250);
      }
   }
}
