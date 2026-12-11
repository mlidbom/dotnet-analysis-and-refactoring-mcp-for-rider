using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Navigation;

/// <summary>
///   Shapes.LegendText's doc comment begins on line 6 of LegendText.cs, and names its AppendLiteral in a cref on line 8.
///   Until 2026-12-11 find_usages gave such a usage the line its doc comment begins on.
/// </summary>
public class When_finding_the_usages_of_a_member_named_in_a_doc_comment(TheSandboxWithTheFixtureSolution sandbox)
{
   [XF] public void the_usage_is_on_the_line_of_the_cref() =>
      sandbox.McpServer.CallTool("find_usages", new { symbolName = "Shapes.LegendText.AppendLiteral" })
             .Must().Contain("\nShapes\\LegendText.cs\n  8: ///   <see cref=\"AppendLiteral\"/> for each piece of text and an AppendFormatted for each value, none of which code names.");
}
