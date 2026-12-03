using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   get_call_hierarchy's incoming tree from the indexer of <c>Shapes.Drawing.Sketch</c>, in the fixture solution with
///   the 2,100 files of C# of its Compze: the tree searches for the indexer's references as find_usages does, and until
///   2026-12-03 took as long, 35 s. Every incoming tree that meets an indexer did, such as the one from
///   <c>Circle.Area</c>, at its second level.
/// </summary>
public class When_asking_who_calls_an_indexer(TheSandboxWithTheFixtureSolution sandbox)
{
   /// <summary>
   ///   The limit of <see cref="When_finding_the_usages_of_an_indexer"/>, which searches for the same references. The
   ///   tree's work took 0.03 s in the sandbox on 2026-12-03, after find_usages had read the files; reading every file of
   ///   the solution takes 6 s even on several threads.
   /// </summary>
   const double SecondsItsWorkMayTake = 2;

   static Lazy<Observed>? _observed;

   readonly Observed _the = (_observed ??= new Lazy<Observed>(() => Observe(sandbox))).Value;

   [XF] public void it_lists_Sketch_Draw_with_the_line_that_reads_the_indexer() =>
      _the.Answer.Must().Contain("\n  Shapes.Drawing.Sketch.Draw  Shapes.Drawing\\Sketch.cs:17\n    22: return $\"{nameof(Measuring.TryMeasure)} {Title} {copy.Title} {Caption} {this[0]} ");

   [XF] public void its_work_takes_less_than_its_time_limit() => _the.Record.Must().Satisfy(it => it.Steps["work"] < SecondsItsWorkMayTake * 1000);

   sealed record Observed(string Answer, ToolCallRecord Record);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = "";
      var indexer = new { filePath = sandbox.PathOf("Shapes.Drawing/Sketch.cs"), line = 32, column = 17, direction = "incoming" };
      var record = sandbox.RecordsOfTheCallsMadeBy(() => answer = sandbox.McpServer.CallTool("get_call_hierarchy", indexer)).Single();
      return new Observed(answer, record);
   }
}
