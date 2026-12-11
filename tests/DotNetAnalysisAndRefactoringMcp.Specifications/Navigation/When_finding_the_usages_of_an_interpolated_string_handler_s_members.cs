using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Navigation;

/// <summary>
///   Shapes.LegendText is an interpolated string handler, and the <c>$"…"</c> in Shapes.Drawing.CircleLegend.For is
///   converted to it: the compiler calls its constructor, its AppendLiteral, and each of its two AppendFormatted
///   overloads, the one taking an object for the values whose type it can't infer. No code names them, and until
///   2026-12-11 find_usages found none of these calls.
/// </summary>
public class When_finding_the_usages_of_an_interpolated_string_handler_s_members(TheSandboxWithTheFixtureSolution sandbox)
{
   const string TheInterpolatedString = "\nShapes.Drawing\\CircleLegend.cs\n  6: public static string For(double radius, bool filled) => Legend.Of($\"circle of radius {radius}, {(filled ? 1 : \"unfilled\")}{null}\");";

   string UsagesOfTheMemberAt(int line, int column) =>
      sandbox.McpServer.CallTool("find_usages", new { filePath = sandbox.PathOf("Shapes/LegendText.cs"), line, column });

   [XF] public void those_of_its_constructor_include_the_interpolated_string() => UsagesOfTheMemberAt(15, 10).Must().Contain(TheInterpolatedString);

   [XF] public void those_of_its_AppendLiteral_include_the_interpolated_string() => UsagesOfTheMemberAt(17, 15).Must().Contain(TheInterpolatedString);

   [XF] public void those_of_its_generic_AppendFormatted_include_the_interpolated_string() => UsagesOfTheMemberAt(19, 15).Must().Contain(TheInterpolatedString);

   [XF] public void those_of_its_AppendFormatted_taking_an_object_include_the_interpolated_string() => UsagesOfTheMemberAt(22, 15).Must().Contain(TheInterpolatedString);
}
