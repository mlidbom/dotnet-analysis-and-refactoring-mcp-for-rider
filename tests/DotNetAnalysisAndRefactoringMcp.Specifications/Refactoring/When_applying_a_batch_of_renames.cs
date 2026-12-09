using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_applying_a_batch_of_renames(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Apply(sandbox));

   [XF] public void the_type_and_its_file_are_renamed() =>
      _the.Answer.Must().Contain("Interval.cs, renamed from Displacement.cs");

   [XF] public void the_old_file_is_gone() => _the.Files.Must().Satisfy(it => !it.Contains("Displacement.cs"));

   [XF] public void the_member_given_by_its_original_qualified_name_is_renamed_in_that_file() =>
      _the.Source.Must().Contain("int Difference(").Contain("Zero => Difference(0, 0)");

   [XF] public void both_parameters_at_columns_in_the_original_file_and_their_references_are_renamed() =>
      _the.Source.Must().Contain("int Difference(int startingCoordinate, int endingCoordinate) => endingCoordinate - startingCoordinate;");

   [XF] public void the_conflicting_rename_is_refused_and_the_missing_symbol_is_reported_in_order() =>
      _the.Answer.Must().Contain("=== [4/8] Shapes.Drawing.Renaming.Displacement.Zero ===\nDidn't rename")
                        .Contain("error conflict:").Contain("=== [5/8] MissingDisplacementMember ===\nerror: Symbol not found");

   [XF] public void the_rename_after_both_failures_reports_what_it_changed() =>
      _the.Answer.Must().Contain("=== [6/8]").Contain("to endingCoordinate.\nChanged 1 file:\n  Shapes.Drawing\\Renaming\\Interval.cs");

   [XF] public void tuple_element_renames_follow_their_carets_to_the_new_file_and_columns() =>
      _the.Source.Must().Contain("(int HorizontalCoordinate, int VerticalCoordinate) Origin()");

   sealed record Observed(string Answer, string Source, string[] Files);

   static Observed Apply(TheSandboxWithTheFixtureSolution sandbox)
   {
      const string type = "Shapes.Drawing.Renaming.Displacement";
      var file = sandbox.PathOf("Shapes.Drawing/Renaming/Displacement.cs");
      var lines = File.ReadAllLines(file);

      object[] renames =
      [
         new { symbolName = type, newName = "Interval" },
         new { symbolName = type + ".Between", newName = "Difference" },
         At(5, "start", "startingCoordinate"),
         new { symbolName = type + ".Zero", newName = "Interval" },
         new { symbolName = "MissingDisplacementMember", newName = "Missing" },
         At(5, "end", "endingCoordinate"),
         At(7, "X", "HorizontalCoordinate"),
         At(7, "Y", "VerticalCoordinate")
      ];
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames });
      var renamed = sandbox.PathOf("Shapes.Drawing/Renaming/Interval.cs");
      return new Observed(answer, File.ReadAllText(renamed), Directory.GetFiles(Path.GetDirectoryName(renamed)!).Select(it => Path.GetFileName(it)).ToArray());

      object At(int line, string oldName, string newName) =>
         new { filePath = file, line, column = lines[line - 1].IndexOfOrdinal(oldName) + 1, newName };
   }
}
