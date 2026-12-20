using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Inspections;

public class When_a_compiled_extension_accepts_a_nullable_type_argument(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Caller = "Shapes.Web/GlazedPicture.cs";
   static readonly string[] ConstraintWarnings = ["CSharpWarnings::CS8714"];

   [XF] public void the_daemon_accepts_inferred_and_explicit_arguments() =>
      sandbox.McpServer.CallTool("get_diagnostics", new { filePath = sandbox.PathOf(Caller) }).Must().NotContain("CS8714");

   [XF] public void inspect_code_does_not_count_the_spurious_warnings() =>
      sandbox.McpServer.CallTool("inspect_code", new { filePath = Caller, inspectionIds = ConstraintWarnings }).Must().Contain("0 issues");

   [XF] public void the_references_resolve() =>
      sandbox.McpServer.CallTool("get_file_errors", new { filePath = Caller }).Must().Contain("0 diagnostics");

   [XF] public void a_real_constraint_and_a_direct_call_of_the_static_method_still_warn() =>
      CheckRealConstraints(sandbox).Split('\n').Count(it => it.Contains("CSharpWarnings::CS8714", StringComparison.Ordinal)).Must().Be(2);

   static string CheckRealConstraints(TheSandboxWithTheFixtureSolution sandbox)
   {
      var file = sandbox.PathOf("Shapes.Web/Constrained.cs");
      var server = sandbox.McpServer;
      try
      {
         server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(file, """
            using Glazes;
            namespace Shapes.Web;
            public static class Constrained
            {
               public static Task<string?> Required(Func<string, Task<string?>> apply) => "clear".RequireAsync(apply);
               public static Task<string?> Direct(Func<string, Task<string?>> apply) => GlazeExtensions.ApplyAsync("clear", apply);
            }
            """));
         return server.CallTool("get_diagnostics", new { filePath = file });
      }
      finally
      {
         File.Delete(file);
      }
   }
}
