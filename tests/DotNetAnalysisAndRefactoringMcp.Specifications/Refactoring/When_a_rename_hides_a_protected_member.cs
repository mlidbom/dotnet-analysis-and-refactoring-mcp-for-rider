using Compze.Must;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_a_rename_hides_a_protected_member(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_preview_explains_the_conflict() => _the.Preview.Must().Contain("error conflict:").Contain("Instrument.Measure");
   [XF] public void the_rename_is_refused_by_default() => _the.Refusal.Must().StartWith("Didn't rename").Contain("applyDespiteConflicts");
   [XF] public void refusal_preserves_the_file() => _the.Unchanged.Must().Contain("Length() => Measure() + this.Measure()");
   [XF] public void an_explicit_request_applies_the_rename() => _the.Applied.Must().StartWith("Renamed");
   [XF] public void both_calls_use_base() => _the.Source.Must().Contain("Measure() => base.Measure() + base.Measure()");
   [XF] public void a_virtual_call_cannot_safely_bypass_dispatch() => _the.Virtual.Must().Contain("Cannot safely qualify").Contain("rolled back");
   [XF] public void the_virtual_call_is_unchanged() => _the.Source.Must().Contain("Reading() => Read()");

   sealed record Observed(string Preview, string Refusal, string Unchanged, string Applied, string Virtual, string Source);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      const string symbol = "Shapes.Drawing.Renaming.MeasuringStick.Length";
      var file = sandbox.PathOf("Shapes.Drawing/Renaming/MeasuringStick.cs");
      var preview = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = symbol, newName = "Measure", dryRun = true });
      var refusal = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = symbol, newName = "Measure" });
      var unchanged = File.ReadAllText(file);
      var applied = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = symbol, newName = "Measure", applyDespiteConflicts = true });
      var unsafeCall = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = "Shapes.Drawing.Renaming.MeasuringStick.Reading", newName = "Read", applyDespiteConflicts = true });
      return new Observed(preview, refusal, unchanged, applied, unsafeCall, File.ReadAllText(file));
   }
}
