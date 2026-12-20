using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_renaming_an_anonymous_type_property(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void the_declarator_and_both_reads_change() =>
      _the.Code.Must().Contain("new { Begun = value, Finished = 1 }").Contain("counts.Begun + counts.Begun");

   [XF] public void a_read_reaches_the_query_projection_and_other_reads() =>
      _the.Code.Must().Contain("select new { Doubled = value * 2 }").Contain("it.Doubled > 0").Contain("Select(it => it.Doubled)");

   [XF] public void both_creations_of_the_same_type_and_their_reads_change() =>
      _the.Code.Must().Contain("new { Quantity = value }").Contain("new { Quantity = 2 }")
                      .Contain("Sum(it => it.Quantity) + first.Quantity + second.Quantity");

   [XF] public void another_shape_keeps_its_property() =>
      _the.Code.Must().Contain("new { Amount = 1, Color = 2 }").Contain("other.Amount");

   [XF] public void an_inferred_property_becomes_explicit_and_its_expression_is_left_alone() =>
      _the.Code.Must().Contain("new { Title = file.Name }").Contain("info.Title + info.Title");

   [XF] public void the_projected_identifier_in_a_batch_targets_the_property_too() =>
      _the.Code.Must().Contain("new { Bytes = file.Length }").Contain("return info.Bytes;");

   [XF] public void a_preview_reports_the_file_and_leaves_it_alone() =>
      _the.Preview.Must().Contain("anonymous type property Started").Contain("AnonymousProjections.cs");

   [XF] public void all_five_renames_succeed() => _the.Answers.Must().Satisfy(it => it.Split("Renamed anonymous type property ").Length == 6);
   [XF] public void the_result_resolves() => _the.Errors.Must().Contain("0 diagnostics");

   sealed record Observed(string Preview, string Code, string Answers, string Errors);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf("Shapes.Drawing/Renaming/AnonymousProjections.cs");
      var server = sandbox.McpServer;
      var preview = server.CallTool("rename_symbol", At("Started =", "Beginning", dryRun: true));
      var answers = new[]
      {
         server.CallTool("rename_symbol", At("Started =", "Begun")),
         server.CallTool("rename_symbol", At("Twice >", "Doubled")),
         server.CallTool("rename_symbol", At("Amount = value", "Quantity")),
         server.CallTool("rename_symbol", new { renames = new[] { At("Name +", "Title"), At("Length }", "Bytes") } })
      };
      return new Observed(preview, File.ReadAllText(filePath), string.Join("\n", answers), server.CallTool("get_file_errors", new { filePath }));

      object At(string text, string newName, bool dryRun = false)
      {
         var lines = File.ReadAllLines(filePath);
         var index = Array.FindIndex(lines, it => it.ContainsOrdinal(text));
         var column = lines[index].IndexOfOrdinal(text) + 1;
         return new { filePath, line = index + 1, column, newName, dryRun };
      }
   }
}
