using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Inspections;

public class When_a_derived_type_calls_private_protected_methods_in_a_friend_assembly(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Caller = "Shapes.Web/PictureFrame.cs";

   [XF] public void the_daemon_accepts_the_internal_and_private_protected_calls() =>
      sandbox.McpServer.CallTool("get_diagnostics", new { filePath = sandbox.PathOf(Caller), minSeverity = "error" }).Must().Contain("no issues");

   [XF] public void inspect_code_accepts_them() =>
      sandbox.McpServer.CallTool("inspect_code", new { filePath = Caller, minSeverity = "error" }).Must().Contain("0 issues");

   [XF] public void the_references_resolve() =>
      sandbox.McpServer.CallTool("get_file_errors", new { filePath = Caller }).Must().Contain("0 diagnostics");

   /// <summary>
   ///   Give Rider a different view of the grant than the compiler. This reproduces the symptoms of
   ///   the Cloyt report even after reloading the caller. Its original cause is unknown.
   /// </summary>
   public class and_only_the_build_sees_the_grant(TheSandboxWithTheFixtureSolution sandbox)
      : When_a_derived_type_calls_private_protected_methods_in_a_friend_assembly(sandbox)
   {
      const string Note = "Rider sees no InternalsVisibleTo from Shapes to Shapes.Web";
      static readonly RunOnce<Observed> Once = new();
      readonly Observed _the = Once.Result(() => Observe(sandbox));

      [XF] public void the_daemon_reports_the_missing_grant_once() =>
         _the.Diagnostics.Split(Note, StringSplitOptions.None).Length.Must().Be(2);
      [XF] public void inspect_code_explains_the_access_errors() => _the.Inspection.Must().Contain(Note);
      [XF] public void the_file_errors_explain_them_too() => _the.Errors.Must().Contain(Note);
      [XF] public void the_plain_internal_call_also_fails() => _the.Errors.Must().Contain("Cannot access symbol 'Label'");
      [XF] public void the_private_protected_failure_remains_visible() => _the.Diagnostics.Must().Contain("Cannot access private protected method 'Caption");
      [XF] public void and_so_does_the_cascade() => _the.Diagnostics.Must().Contain("Cannot resolve symbol 'Length'");
      [XF] public void restoring_the_grant_clears_the_errors() => _the.Restored.Must().Contain("no issues");

      sealed record Observed(string Diagnostics, string Inspection, string Errors, string Restored);

      static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
      {
         var server = sandbox.McpServer;
         var declaring = sandbox.PathOf("Shapes/Shapes.csproj");
         var caller = sandbox.PathOf(Caller);
         var original = File.ReadAllText(declaring);
         string diagnostics, inspection, errors;
         try
         {
            const string buildOnly = """<InternalsVisibleTo Condition="'$(DesignTimeBuild)' != 'true'" """;
            File.WriteAllText(declaring, original.Replace("<InternalsVisibleTo ", buildOnly, StringComparison.Ordinal));
            Reload(declaring);
            Reload(caller);
            diagnostics = Diagnostics();
            inspection = server.CallTool("inspect_code", new { filePath = caller, minSeverity = "error" });
            errors = server.CallTool("get_file_errors", new { filePath = caller });
         }
         finally
         {
            File.WriteAllText(declaring, original);
            Reload(declaring);
         }
         return new Observed(diagnostics, inspection, errors, Diagnostics());

         void Reload(string path) => server.CallTool("reload_projects", new { filePaths = new[] { path } });
         string Diagnostics() => server.CallTool("get_diagnostics", new { filePath = caller, minSeverity = "error" });
      }
   }
}
