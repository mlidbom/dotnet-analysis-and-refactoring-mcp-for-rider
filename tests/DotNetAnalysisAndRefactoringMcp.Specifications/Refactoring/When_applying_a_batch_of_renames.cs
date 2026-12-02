using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_applying_a_batch_of_renames(TheSandboxWithTheFixtureSolution sandbox)
{
   static Observed? _observed;
   readonly Observed _the = _observed ??= Apply(sandbox);

   [XF] public void the_type_and_its_file_are_renamed() =>
      _the.Answer.Must().Contain("Interval.cs, renamed from Displacement.cs");

   [XF] public void the_member_given_by_its_original_qualified_name_is_renamed_in_that_file() =>
      _the.Source.Must().Contain("int Difference(").Contain("Zero => Difference(0, 0)");

   [XF] public void both_parameters_at_columns_in_the_original_file_and_their_references_are_renamed() =>
      _the.Source.Must().Contain("int Difference(int startingCoordinate, int endingCoordinate) => endingCoordinate - startingCoordinate;");

   [XF] public void the_conflicting_rename_is_refused_and_the_missing_symbol_is_reported_in_order() =>
      _the.Answer.Must().Contain("=== [4/6] Shapes.Drawing.Renaming.Displacement.Zero ===\nDidn't rename")
                        .Contain("error conflict:").Contain("=== [5/6] MissingDisplacementMember ===\nerror: Symbol not found");

   [XF] public void the_rename_after_both_failures_reports_what_it_changed() =>
      _the.Answer.Must().Contain("=== [6/6]").Contain("to endingCoordinate.\nChanged 1 file:\n  Shapes.Drawing\\Renaming\\Interval.cs");

   sealed record Observed(string Answer, string Source);

   static Observed Apply(TheSandboxWithTheFixtureSolution sandbox)
   {
      const string type = "Shapes.Drawing.Renaming.Displacement";
      var file = sandbox.PathOf("Shapes.Drawing/Renaming/Displacement.cs");
      var declaration = File.ReadAllLines(file)[4];
      object Parameter(string oldName, string newName) =>
         new { filePath = file, line = 5, column = declaration.IndexOf(oldName, StringComparison.Ordinal) + 1, newName };

      object[] renames =
      [
         new { symbolName = type, newName = "Interval" },
         new { symbolName = type + ".Between", newName = "Difference" },
         Parameter("start", "startingCoordinate"),
         new { symbolName = type + ".Zero", newName = "Interval" },
         new { symbolName = "MissingDisplacementMember", newName = "Missing" },
         Parameter("end", "endingCoordinate")
      ];
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames });
      var renamed = sandbox.PathOf("Shapes.Drawing/Renaming/Interval.cs");
      return new Observed(answer, File.ReadAllText(File.Exists(renamed) ? renamed : file));
   }
}
