using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Processes;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   Only the restore sees the reference from Shapes to Pigments. The caller in Shapes.Drawing can only
///   reach Pigments once Rider has taken in the new <c>project.assets.json</c> from disk.
/// </summary>
public class When_a_restore_adds_a_transitive_reference(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_caller_could_not_resolve_the_type_before_the_restore() => _the.Before.Must().Contain("Cannot resolve symbol 'Pigments'");
   [XF] public void the_rename_immediately_after_the_restore_finds_the_caller() => _the.Answer.Must().Contain("Palette.cs");
   [XF] public void and_changes_it_on_disk() => _the.After.Must().Contain("Pigments.Pigment.YellowOchre()");
   [XF] public void a_read_takes_in_the_restore_that_removes_the_reference() => _the.Removed.Must().Contain("Cannot resolve symbol 'Pigments'");

   sealed record Observed(string Before, string Answer, string After, string Removed);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var caller = sandbox.PathOf("Shapes.Drawing/Palette.cs");
      var server = sandbox.McpServer;
      server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(caller, """
         namespace Shapes.Drawing;
         public static class Palette
         {
            public static string Yellow => Pigments.Pigment.Ochre();
         }
         """));
      try
      {
         var before = CheckCaller();
         var answer = RenameWithReference();
         return new Observed(before, answer, File.ReadAllText(caller), CheckCaller());
      }
      finally
      {
         File.Delete(caller);
      }

      string CheckCaller() => server.CallTool("get_file_errors", new { filePath = caller });

      string RenameWithReference()
      {
         try
         {
            Restore("true");
            return server.CallTool("rename_symbol", new { symbolName = "Pigments.Pigment.Ochre", newName = "YellowOchre" });
         }
         finally
         {
            Restore("false");
         }
      }

      void Restore(string withPigments) =>
         ExternalCommand.Run("dotnet", ["restore", "Shapes.Drawing.csproj", "-p:WithPigments=" + withPigments], sandbox.PathOf("Shapes.Drawing"));
   }
}
