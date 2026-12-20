using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A rename of <c>Shapes.Drawing.Renaming.Thermometer.Freezing</c>, which tuples passed to a generic method read, whose
///   elements C# names after the field unless two elements have its name. Rider's Rename writes the old name out for
///   every such element, and on 2026-12-11 so wrote the same name for two elements in MachineStalls, which didn't compile
///   (CS8127).
/// </summary>
/// <remarks>
///   It changes files, so it previews and renames once, for every fact: xUnit makes an instance per fact, and runs a
///   class's facts one at a time.
/// </remarks>
public class When_renaming_a_field_that_names_tuple_elements(TheSandboxWithTheFixtureSolution sandbox)
{
   const string TheElementCSharpNamesByIt = "\n  Shapes.Drawing\\Renaming\\Thermometer.cs:18: public static int FreezingReadByItsName() => Same((Freezing: Frost, Boiling)).Freezing;";

   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void two_elements_it_names_alike_get_no_name_written() => _the.Source.Must().Contain("FreezingTwice() => Same((Frost, Frost));");

   [XF] public void an_element_whose_name_another_element_has_written_gets_no_name_written() =>
      _the.Source.Must().Contain("FreezingAfterAWrittenName() => Same((Freezing: Boiling, Frost));");

   [XF] public void the_element_CSharp_names_by_it_keeps_its_old_name_written() =>
      _the.Source.Must().Contain("FreezingReadByItsName() => Same((Freezing: Frost, Boiling)).Freezing;");

   [XF] public void the_answer_says_the_old_name_is_written_out_for_one_element() =>
      _the.Rename.Must().Contain("\nRider's Rename writes the old name out for 1 tuple element that C# names by it");

   [XF] public void and_lists_that_element_by_its_file_and_line() => _the.Rename.Must().Contain(TheElementCSharpNamesByIt);

   [XF] public void the_preview_lists_that_element_too() => _the.Preview.Must().Contain(TheElementCSharpNamesByIt);

   [XF] public void an_array_element_takes_its_labels_from_the_array_type() => _the.Source.Must().Contain("[] { (Frost, Boiling) }");
   [XF] public void a_collection_element_takes_its_labels_from_the_collection_type() => _the.Source.Must().Contain("Collection() => [(Frost, Boiling)]");
   [XF] public void a_typed_declaration_needs_no_label() => _the.Source.Must().Contain("Range = (Frost, Boiling)");
   [XF] public void an_argument_takes_its_labels_from_the_parameter() => _the.Source.Must().Contain("Difference((Frost, Boiling))");
   [XF] public void a_return_takes_its_labels_from_the_return_type() => _the.Source.Must().Contain("Limits() => (Frost, Boiling)");
   [XF] public void an_inferred_array_type_drops_inconsistent_labels() => _the.Source.Must().Contain("new[] { (Frost, Boiling), (Boiling, Frost) }");
   [XF] public void a_conditional_drops_inconsistent_labels() => _the.Source.Must().Contain("cold ? (Frost, 1) : (Boiling, 2)");

   sealed record Observed(string Preview, string Rename, string Source);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      const string field = "Shapes.Drawing.Renaming.Thermometer.Freezing";
      var preview = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = field, newName = "Frost", dryRun = true });
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { symbolName = field, newName = "Frost" });
      return new Observed(preview, answer, File.ReadAllText(sandbox.PathOf("Shapes.Drawing/Renaming/Thermometer.cs")));
   }
}
