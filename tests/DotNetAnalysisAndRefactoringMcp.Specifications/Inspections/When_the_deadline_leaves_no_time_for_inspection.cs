using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Inspections;

public class When_the_deadline_leaves_no_time_for_inspection(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly string _answer = sandbox.McpServer.CallWithMeta("inspect_code",
      new { filePaths = new[] { "Shapes.Web/PictureFrame.cs", "Shapes.Drawing/Exporting.cs" } },
      new JsonObject { ["dev.magnus.royder/answerWithinSeconds"] = 5 }).Text;

   [XF] public void it_identifies_the_unchecked_files() =>
      _answer.Must().Contain("may be stale").Contain("get_diagnostics").Contain("PictureFrame.cs").Contain("Exporting.cs");

   [XF] public void it_does_not_report_a_clean_inspection() => _answer.Must().NotContain("0 issues");
}
