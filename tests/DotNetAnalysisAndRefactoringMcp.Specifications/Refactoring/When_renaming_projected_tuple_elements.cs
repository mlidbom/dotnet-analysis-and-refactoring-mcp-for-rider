using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_renaming_projected_tuple_elements(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void both_elements_are_found_in_the_batch() => _the.Batch.Must().NotContain("no longer available").Contain("to Value.");
   [XF] public void both_labels_follow_the_return_type() => _the.Source.Must().Contain("Passed: it.Length > 0, Value: it.Trim()");
   [XF] public void both_uses_follow_the_return_type() => _the.Source.Must().Contain("First(it => it.Passed).Value");
   [XF] public void the_filter_rename_changes_code() => _the.Filter.Must().NotContain("Changed no file").Contain("Changed 1 file");
   [XF] public void the_filter_uses_the_new_label() => _the.Source.Must().Contain("Fproj: it.Length").Contain("Where(it => it.Fproj").Contain("words.Select(it => it.Fproj)");
   [XF] public void the_unrelated_projection_is_untouched() => _the.Source.Must().Contain("var others = Words.Select(it => (Word: it, Project: it.Length))").Contain("others.Select(it => it.Project)");
   [XF] public void the_list_keeps_var_and_changes_its_label() => _the.Source.Must().Contain("var pieces = Words.Select(it => (Pow: it,");
   [XF] public void the_local_function_reads_the_new_label() => _the.Source.Must().Contain("pieces.Select(it => it.Pow)");
   [XF] public void the_file_resolves() => _the.Errors.Must().Contain("0 diagnostics");
   [XF] public void a_direct_return_supplies_the_new_label() => _the.Source.Must().Contain("First() => (Number: Words.Length").Contain("First().Number");
   [XF] public void a_return_statement_supplies_the_new_label() => _the.Source.Must().Contain("(Position: it.Length").Contain("Rankings()[0].Position");
   [XF] public void a_tuple_argument_follows_its_parameter() => _the.Source.Must().Contain("Width((Length: 1").Contain("shape.Length");
   [XF] public void starting_at_a_literal_keeps_var_and_updates_its_readers() =>
      _the.Source.Must().Contain("var scores = Words.Select(it => (Points: it.Length").Contain("scores.Sum(it => it.Points)");

   sealed record Observed(string Batch, string Filter, string Source, string Errors);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf("Shapes.Drawing/Renaming/Projections.cs");
      var server = sandbox.McpServer;
      var batch = server.CallTool("rename_symbol", new { renames = new[] { At("IsWell,", "Passed"), At("WhatItFound)", "Value") } });
      var filter = server.CallTool("rename_symbol", At("Project >", "Fproj"));
      server.CallTool("rename_symbol", At("Piece)", "Pow"));
      server.CallTool("rename_symbol", At("Count,", "Number"));
      server.CallTool("rename_symbol", At("Rank,", "Position"));
      server.CallTool("rename_symbol", At("Size,", "Length"));
      server.CallTool("rename_symbol", At("Score:", "Points"));
      return new Observed(batch, filter, File.ReadAllText(filePath), server.CallTool("get_file_errors", new { filePath }));

      object At(string text, string newName)
      {
         var lines = File.ReadAllLines(filePath);
         var index = Array.FindIndex(lines, it => it.ContainsOrdinal(text));
         return new { filePath, line = index + 1, column = lines[index].IndexOfOrdinal(text) + 1, newName };
      }
   }
}
