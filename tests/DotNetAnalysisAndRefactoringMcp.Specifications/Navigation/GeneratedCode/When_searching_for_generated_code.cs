using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using static DotNetAnalysisAndRefactoringMcp.Specifications.TheFixtureSourceGenerator;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Navigation.GeneratedCode;

/// <summary>
///   search_symbol for "Ruler", which the names of Shapes.Ruler and Shapes.RulerUnit hold: both of them
///   <see cref="TheFixtureSourceGenerator"/> writes, in Ruler.g.cs.
/// </summary>
/// <remarks>
///   It searched for "u", which Shapes.Ruler.Doubled holds too, until the fixture's Compze made that thousands of
///   results, past the 200 an answer lists (2026-12-03).
/// </remarks>
public class When_searching_for_generated_code(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly string _found = sandbox.McpServer.CallTool("search_symbol", new { query = "Ruler" });

   /// <summary>
   ///   Until 2026-11-26 every generated declaration was the same to the search, so it listed only the first it found.
   /// </summary>
   [XF] public void it_lists_each_generated_declaration_it_finds_in_its_generated_file() =>
      _found.Must().Satisfy(it => it.ContainsOrdinal($"{FileNamed("Ruler.g.cs")}:4") && it.ContainsOrdinal($"{FileNamed("Ruler.g.cs")}:10"));
}
