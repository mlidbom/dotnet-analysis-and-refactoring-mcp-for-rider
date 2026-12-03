using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   <c>get_file_errors</c> on the largest file of the fixture's Compze, <c>ITypermediaTommandHandlerRegistrarCE.cs</c>,
///   66 KB of generic extension methods.
/// </summary>
public class When_checking_a_large_file_for_errors(TheSandboxWithTheFixtureSolution sandbox)
{
   /// <summary>Six times the 0.4 to 0.8 s it took in the sandbox on 2026-12-03.</summary>
   const double SecondsItMayTake = 5;

   static Lazy<Observed>? _observed;

   readonly Observed _the = (_observed ??= new Lazy<Observed>(() => Observe(sandbox))).Value;

   [XF] public void it_finds_none() => _the.Answer.Must().Contain("0 diagnostics");

   [XF] public void the_call_takes_less_than_its_time_limit() => _the.Record.Must().Satisfy(it => it.TotalMs < SecondsItMayTake * 1000);

   sealed record Observed(string Answer, ToolCallRecord Record);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = "";
      var file = sandbox.PathOf("Compze/src/Compze.Tessaging/Typermedia/ITypermediaTommandHandlerRegistrarCE.cs");
      var record = sandbox.RecordsOfTheCallsMadeBy(() => answer = sandbox.McpServer.CallTool("get_file_errors", new { filePath = file })).Single();
      return new Observed(answer, record);
   }
}
