using Compze.Must;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_a_batch_leaves_an_unresolved_call(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<string> Once = new();
   readonly string _answer = Once.Result(() => Observe(sandbox));

   [XF] public void the_applied_rename_warns_about_the_broken_call() => _answer.Must().Contain("WARNING: Rider found new errors").Contain("Ambiguity.cs:6:");
   [XF] public void it_excludes_preexisting_errors() => _answer.Must().NotContain("Cannot resolve symbol 'OldError'");

   static string Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf("Shapes.Drawing/Ambiguity.cs");
      var server = sandbox.McpServer;
      server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(filePath, """
         namespace Shapes.Drawing;
         public class Ambiguity
         {
            public int One() => 1;
            public int Two() => 2;
            public int Caller() => One();
            public int Previous() => OldError();
         }
         """));
      try
      {
         return server.CallTool("rename_symbol", new { applyDespiteConflicts = true, renames = new[] { new { filePath, line = 4, column = 15, newName = "Two" } } });
      }
      finally
      {
         File.Delete(filePath);
      }
   }
}
