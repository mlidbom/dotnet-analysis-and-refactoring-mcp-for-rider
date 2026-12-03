using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving.ToolCallRecords;

/// <summary>find_usages of a symbol the fixture solution doesn't have, which it answers with an error.</summary>
public class When_a_tool_answers_with_an_error(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly ToolCallRecord _record = sandbox.RecordsOfTheCallsMadeBy(() => sandbox.McpServer.CallTool("find_usages", new { symbolName = "NoSymbolOfThisNameAnywhere" })).Single();

   [XF] public void its_record_says_so() => _record.Error.Must().BeTrue();
}
