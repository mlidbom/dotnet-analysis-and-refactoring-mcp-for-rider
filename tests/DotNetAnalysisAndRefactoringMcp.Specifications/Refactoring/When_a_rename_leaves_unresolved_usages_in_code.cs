using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>Callers on unknown types alongside calls to the renamed method, its overload and another type's method.</summary>
public class When_a_rename_leaves_unresolved_usages_in_code(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_preview_warns_about_the_call_it_would_leave() =>
      _the.Preview.Must().Contain("WARNING: the rename would leave");

   [XF] public void the_preview_locates_the_unresolved_call() =>
      _the.Preview.Must().Contain(@"Shapes.Drawing\Printer.cs:8: Missing.PrintShape();");

   [XF] public void the_answer_warns_about_the_call_it_left() =>
      _the.Answer.Must().Contain("WARNING: the rename left");

   [XF] public void the_answer_locates_the_unresolved_call() =>
      _the.Answer.Must().Contain(@"Shapes.Drawing\Printer.cs:8: Missing.PrintShape();");

   [XF] public void the_preview_leaves_out_the_overload() => _the.Preview.Must().NotContain("Printer.cs:9:");
   [XF] public void the_answer_leaves_out_the_overload() => _the.Answer.Must().NotContain("Printer.cs:9:");
   [XF] public void the_answer_leaves_out_strings_and_comments() => _the.Answer.Must().NotContain("Printer.cs:10:");
   [XF] public void the_preview_leaves_out_the_resolved_call() => _the.Preview.Must().NotContain("Printer.cs:11:");
   [XF] public void the_answer_leaves_out_the_other_types_method() => _the.Answer.Must().NotContain("Printer.cs:12:");
   [XF] public void the_rename_reaches_the_resolved_call() => _the.After.Must().Contain("PrintOutline();");
   [XF] public void the_answer_lists_the_tenth_unresolved_line() => _the.Answer.Must().Contain("Missing9.PrintShape();");
   [XF] public void the_answer_omits_the_eleventh() => _the.Answer.Must().NotContain("Missing10.PrintShape();");
   [XF] public void the_answer_says_the_list_was_cut_short() => _the.Answer.Must().Contain("Showing only the first 10 lines");

   sealed record Observed(string Preview, string Answer, string After);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var file = sandbox.PathOf("Shapes.Drawing/Printer.cs");
      var server = sandbox.McpServer;
      var moreCalls = Enumerable.Range(1, 10).Select(it => $"Missing{it}.PrintShape();");
      server.ChangeOnDiskAndWaitForTheFileWatcher(() => File.WriteAllText(file, $$"""
         namespace Shapes.Drawing;
         public static class Printer
         {
            static void PrintShape() {}
            static void PrintShape(int copies) {}
            public static void PrintAll()
            {
               Missing.PrintShape();
               PrintShape(2);
               System.Console.WriteLine("PrintShape"); // PrintShape
               PrintShape();
               OtherPrinter.PrintShape();
               {{string.Join("\n      ", moreCalls)}}
            }
         }
         public static class OtherPrinter { public static void PrintShape() {} }
         """));
      try
      {
         var preview = Rename(true);
         return new Observed(preview, Rename(false), File.ReadAllText(file));
      }
      finally
      {
         File.Delete(file);
      }

      string Rename(bool dryRun) =>
         server.CallTool("rename_symbol", new { filePath = file, line = 4, column = 18, newName = "PrintOutline", dryRun });
   }
}
