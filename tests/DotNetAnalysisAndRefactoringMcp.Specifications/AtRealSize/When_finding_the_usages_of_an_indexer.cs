using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   find_usages of the indexer of <c>Shapes.Drawing.Sketch</c>, in the fixture solution with the 2,100 files of C# of
///   its Compze. An indexer is written as no word, so ReSharper's finder can't narrow the files it reads by its word
///   index. Until 2026-12-03 the call read every file of the solution, and took 22 to 35 s. Now it reads the 52 files of
///   the sprojs that can see the indexer, as Rider's own Find Usages does.
/// </summary>
public class When_finding_the_usages_of_an_indexer(TheSandboxWithTheFixtureSolution sandbox)
{
   /// <summary>
   ///   About eight times the 0.23 s it took in the sandbox on 2026-12-03, the first time. Reading every file of the
   ///   solution took 16 to 36 s, and 6 s on several threads.
   /// </summary>
   const double SecondsItsWorkMayTake = 2;

   static Lazy<Observed>? _observed;

   readonly Observed _the = (_observed ??= new Lazy<Observed>(() => Observe(sandbox))).Value;

   [XF] public void it_lists_the_use_in_Sketch_Draw() =>
      _the.Answer.Must().Contain("\nShapes.Drawing\\Sketch.cs\n  22: return $\"{nameof(Measuring.TryMeasure)} {Title} {copy.Title} {Caption} {this[0]} ");

   [XF] public void its_work_takes_less_than_its_time_limit() => _the.Record.Must().Satisfy(it => it.Steps["work"] < SecondsItsWorkMayTake * 1000);

   sealed record Observed(string Answer, ToolCallRecord Record);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = "";
      var indexer = new { filePath = sandbox.PathOf("Shapes.Drawing/Sketch.cs"), line = 32, column = 17 };
      var record = sandbox.RecordsOfTheCallsMadeBy(() => answer = sandbox.McpServer.CallTool("find_usages", indexer)).Single();
      return new Observed(answer, record);
   }
}
