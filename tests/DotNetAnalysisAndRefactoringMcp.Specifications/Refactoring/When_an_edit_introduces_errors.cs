using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_an_edit_introduces_errors(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_fix_reports_that_it_was_applied() => JsonNode.Parse(_the.Answer)!["applied"]!.GetValue<bool>().Must().BeTrue();
   [XF] public void the_answer_warns_about_the_new_errors() => _the.Answer.Must().Contain("WARNING: Rider found new errors");
   [XF] public void it_locates_the_unresolved_call() => _the.Answer.Must().Contain("LonelyGauge.cs:5:").Contain("MissingCall");
   [XF] public void it_distinguishes_an_identical_error_further_down() => _the.Answer.Must().NotContain("LonelyGauge.cs:8:");
   [XF] public void it_locates_the_illegal_access() => _the.Answer.Must().Contain("LonelyGauge.cs:6:").Contain("Cannot access symbol");
   [XF] public void it_leaves_out_the_existing_error_despite_the_line_shift() => _the.Answer.Must().NotContain("OldError");
   [XF] public void a_later_rename_does_not_repeat_the_errors() => _the.Rename.Must().NotContain("WARNING: Rider found new errors");
   [XF] public void a_short_check_says_so() => _the.Short.Must().Contain("checking for new errors reached its time limit");

   sealed record Observed(string Answer, string Rename, string Short);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf("Shapes.Drawing/LonelyGauge.cs");
      var server = sandbox.McpServer;
      server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(filePath, """
         namespace Shapes.Drawing;
         public class Gauge { protected void Read() {} }
         public class LonelyGauge : Gauge
         {
            void Existing() => OldError();
            void Duplicate() => MissingCall();
         }
         """));
      try
      {
         const string fixId = "Call missing members";
         TheFixtureAnalyzer.WaitUntilRiderOffers(server, filePath, (3, 14), fixId);
         var answer = server.CallTool("apply_quick_fix", new { filePath, line = 3, column = 14, fixId });
         var renamed = server.CallTool("rename_symbol", new { symbolName = "Shapes.Drawing.LonelyGauge.Existing", newName = "PreviouslyBroken" });
         var limited = server.CallWithMeta("rename_symbol", new { symbolName = "Shapes.Drawing.LonelyGauge.PreviouslyBroken", newName = "Before" },
                                           new JsonObject { ["dev.magnus.royder/errorCheckSeconds"] = 0 }).Text;
         return new Observed(answer, renamed, limited);
      }
      finally
      {
         File.Delete(filePath);
      }
   }
}
