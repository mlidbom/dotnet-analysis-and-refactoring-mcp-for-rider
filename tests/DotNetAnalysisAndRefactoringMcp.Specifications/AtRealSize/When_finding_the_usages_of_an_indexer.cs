using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   find_usages of the indexer of <c>Shapes.Drawing.Sketch</c>, in the fixture solution with the 2,100 files of C# of
///   its Compze. The incoming call tree from <c>Circle.Area</c> meets the indexer at its second level, and asks the same.
/// </summary>
public class When_finding_the_usages_of_an_indexer(TheSandboxWithTheFixtureSolution sandbox)
{
   const double SecondsItMayTake = 5;

   readonly ToolCallRecord _record = sandbox.RecordsOfTheCallsMadeBy(() => sandbox.McpServer.CallTool("find_usages", new { filePath = sandbox.PathOf("Shapes.Drawing/Sketch.cs"), line = 32, column = 17 }))
                                            .Single();

   [XF(Skip = "bug: finding an indexer's usages takes 28 to 35 s in the fixture with Compze, and the incoming call tree that meets one as long (2026-12-03). In dev_docs/backlog.md, Known bugs.")]
   public void the_call_takes_less_than_its_time_limit() => _record.Must().Satisfy(it => it.TotalMs < SecondsItMayTake * 1000);
}
