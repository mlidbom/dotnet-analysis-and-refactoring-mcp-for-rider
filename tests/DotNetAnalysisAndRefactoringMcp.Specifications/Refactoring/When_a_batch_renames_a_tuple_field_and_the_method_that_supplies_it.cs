using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_a_batch_renames_a_tuple_field_and_the_method_that_supplies_it(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   const string Tuple = "(int Added, string? RemovalError, int RunCount, string? DeletionError)";

   [XF] public void all_three_labels_change_in_the_field() => _the.Source.Must().Contain($"readonly {Tuple} _results");
   [XF] public void all_three_labels_change_in_the_return_type() => _the.Source.Must().Contain($"Task<{Tuple}> MakeChanges()");
   [XF] public void neither_label_is_needed_to_compare_the_first_tuple() =>
      _the.Source.Must().Contain("(_results.RemovalError, _results.RunCount, true).Must()");
   [XF] public void the_other_comparison_needs_no_label_either() => _the.Source.Must().Contain("(_results.DeletionError, false).Must()");
   [XF] public void no_target_is_lost() => _the.Answer.Must().NotContain("error:").NotContain("no longer available");
   [XF] public void the_first_repeated_target_identifies_the_earlier_item() => _the.Answer.Must().Contain("already renamed by item 2 to RemovalError");
   [XF] public void the_second_repeated_target_identifies_the_earlier_item() => _the.Answer.Must().Contain("already renamed by item 4 to RunCount");
   [XF] public void the_third_repeated_target_identifies_the_earlier_item() => _the.Answer.Must().Contain("already renamed by item 6 to DeletionError");
   [XF] public void the_answer_reports_no_preserved_labels() => _the.Answer.Must().NotContain("writes the old name out");
   [XF] public void the_file_resolves() => _the.Errors.Must().Contain("0 diagnostics");

   sealed record Observed(string Answer, string Source, string Errors);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf("Shapes.Drawing/Renaming/RecordedChanges.cs");
      var lines = File.ReadAllLines(filePath);
      var field = Array.FindIndex(lines, it => it.ContainsOrdinal("readonly ("));
      var method = Array.FindIndex(lines, it => it.ContainsOrdinal("async Task<"));
      object[] renames =
      [
         At(field, "_told", "_results"),
         At(field, "WhyRemovalFailed", "RemovalError"), At(method, "WhyRemovalFailed", "RemovalError"),
         At(field, "RunsReported", "RunCount"), At(method, "RunsReported", "RunCount"),
         At(field, "WhyDeletionFailed", "DeletionError"), At(method, "WhyDeletionFailed", "DeletionError")
      ];
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames });
      return new Observed(answer, File.ReadAllText(filePath), sandbox.McpServer.CallTool("get_file_errors", new { filePath }));

      object At(int index, string oldName, string newName) =>
         new { filePath, line = index + 1, column = lines[index].IndexOfOrdinal(oldName) + 1, newName };
   }
}
