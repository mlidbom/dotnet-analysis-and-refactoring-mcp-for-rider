using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>Range variables declared in different clauses of <c>Renaming.PixelQueries</c>.</summary>
public class When_renaming_a_query_range_variable(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void let_renames_all_six_uses_across_where_orderby_and_select() =>
      _the.Code.Must().Contain("let timedPixel = pixels[key]").Contain("where timedPixel.At >= since")
                      .Contain("orderby timedPixel.At").Contain("select timedPixel.Value + timedPixel.Value + timedPixel.At + timedPixel.At");

   [XF] public void an_unrelated_parameter_of_the_same_spelling_stays_as_it_was() =>
      _the.Code.Must().Contain("Unrelated(int timed) => timed;");

   [XF] public void another_query_with_the_same_let_binding_is_unchanged() =>
      _the.Code.Must().Contain("let timed = pixels[key]").Contain("select timed.At;");

   [XF] public void renaming_at_a_use_preserves_the_projected_property() =>
      _the.Code.Must().Contain("let brightness = value * 2").Contain("where brightness > 0")
                      .Contain("new { intensity = brightness }").Contain("it => it.intensity");

   [XF] public void from_renames_uses_in_the_next_from_and_in_select() =>
      _the.Code.Must().Contain("from scanLine in rows").Contain("in scanLine").Contain("+ scanLine.Length;");

   [XF] public void a_second_from_renames_uses_in_where_and_select() =>
      _the.Code.Must().Contain("from sample in").Contain("where sample > 0").Contain("select sample +");

   [XF] public void into_renames_the_continuation_variable_and_its_uses() =>
      _the.Code.Must().Contain("into groupOfPixels").Contain("where groupOfPixels.Any()").Contain("select groupOfPixels.Sum();");

   [XF] public void join_renames_the_variable_in_equals() =>
      _the.Code.Must().Contain("join possibleKey in keys on pixel equals possibleKey");

   [XF] public void join_into_renames_the_group_and_its_uses() =>
      _the.Code.Must().Contain("into matchingKeys").Contain("where matchingKeys.Any()").Contain("select matchingKeys.Count() + pixel;");

   [XF] public void from_reaches_all_clauses_across_three_let_bindings_in_a_collection_expression() =>
      _the.Code.Must().Contain("from vertex in points").Contain("where vertex.Label is not null").Contain("let label = vertex.Label!")
                      .Contain("let x = vertex.X").Contain("orderby vertex.X").Contain("select label + width + vertex.X + vertex.Label");

   [XF] public void another_from_with_the_same_spelling_renames_independently_across_let_and_from() =>
      _the.Code.Must().Contain("from samples in points").Contain("let count = samples.Length").Contain("from value in samples")
                      .Contain("select (Key: samples.Length, scaled)");

   [XF] public void let_renames_the_null_check_and_the_tuple_projection_before_the_method_chain() =>
      _the.Code.Must().Contain("let content = rows[index]").Contain("where content is not null").Contain("select (Id: index, content.Length)");

   [XF] public void no_rename_warns_about_usages_left_behind() => _the.Answers.Must().NotContain("WARNING");
   [XF] public void every_rename_succeeds() => _the.Answers.Must().Satisfy(it => it.Split("Renamed ").Length == 11);
   [XF] public void the_queries_still_resolve() => _the.Errors.Must().Contain("0 diagnostics");

   sealed record Observed(string Code, string Answers, string Errors);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf("Shapes.Drawing/Renaming/PixelQueries.cs");
      var server = sandbox.McpServer;
      var answers = new[]
      {
         At("let ", "timed", "timedPixel"),
         At("from ", "row", "scanLine"),
         At("from ", "cell", "sample"),
         At("into ", "parity", "groupOfPixels"),
         At("join ", "candidate", "possibleKey"),
         At("into ", "matches", "matchingKeys"),
         At("from ", "point", "vertex"),
         At("from ", "point", "samples"),
         At("let ", "text", "content"),
         At("where ", "intensity", "brightness")
      };
      return new Observed(File.ReadAllText(filePath), string.Join("\n", answers), server.CallTool("get_file_errors", new { filePath }));

      string At(string clause, string oldName, string newName)
      {
         var lines = File.ReadAllLines(filePath);
         var index = Array.FindIndex(lines, it => it.ContainsOrdinal(clause + oldName));
         var column = lines[index].IndexOfOrdinal(clause + oldName) + clause.Length + 1;
         return server.CallTool("rename_symbol", new { filePath, line = index + 1, column, newName });
      }
   }
}
