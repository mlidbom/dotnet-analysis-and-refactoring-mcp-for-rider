using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>Each method of <c>ParameterRenames.IPixelMap</c> has a rename of its own.
/// The two implementations use different parameter snames.</summary>
public class When_renaming_a_parameter_in_a_hierarchy(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Interface = "Shapes/ParameterRenames/IPixelMap.cs";
   const string Local = "Shapes/ParameterRenames/PixelMap.cs";
   const string Other = "Shapes.Drawing/ParameterRenames/ScreenMap.cs";
   const string Calls = "Shapes.Drawing/ParameterRenames/PixelCalls.cs";
   const string Base = "Shapes/ParameterRenames/PixelOrder.cs";
   const string Derived = "Shapes.Drawing/ParameterRenames/ScreenOrder.cs";

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void the_preview_lists_every_member() =>
      _the.Preview.Must().Contain("Would rename").Contain("IPixelMap.Scale").Contain("ParameterRenames.PixelMap.Scale").Contain("ScreenMap.Scale").Contain("Would change 4 files");

   [XF] public void the_preview_leaves_every_file_untouched() => _the.AfterPreview.Must().Be(_the.Before);

   [XF] public void the_interface_and_both_implementations_change_by_position() =>
      _the.Code.Must().Contain("Scale(int coordinate);").Contain("Scale(int coordinate) => coordinate * 2").Contain("Scale(int coordinate) => coordinate * 3");

   [XF] public void the_answer_lists_all_three_members() =>
      _the.FromInterface.Must().Contain("IPixelMap.Scale").Contain("ParameterRenames.PixelMap.Scale").Contain("ScreenMap.Scale");

   [XF] public void the_named_arguments_follow_the_declaration_each_call_uses() =>
      _the.Code.Must().Contain("map.Scale(coordinate: 1) + new PixelMap().Scale(coordinate: 2) + new ScreenMap().Scale(coordinate: 3)");

   [XF] public void the_overload_with_a_parameter_of_the_same_sname_is_untouched() =>
      _the.Code.Must().Contain("Scale(int pixel, int factor) => pixel * factor");

   [XF] public void starting_in_the_other_sproj_reaches_the_interface_and_the_sibling_implementation() =>
      _the.Code.Must().Contain("Reflect(int position);").Satisfy(it => it.Split("Reflect(int position) => -position").Length == 3);

   [XF] public void opting_out_changes_only_the_selected_parameter_and_its_usages() =>
      _the.Code.Must().Contain("Crop(int source);").Contain("Crop(int pixel) =>").Contain("Crop(int point) =>").Contain("map.Crop(source: 1) + new PixelMap().Crop(pixel: 2)");

   [XF] public void a_conflict_with_the_other_implementations_second_parameter_refuses_the_item() =>
      _the.Batch.Must().Contain("Didn't rename").Contain("error conflict:").Contain("offset");

   [XF] public void no_part_of_the_refused_item_is_saved() =>
      _the.Code.Must().Contain("Translate(int pixel, int distance);").Contain("Translate(int pixel, int distance) => pixel + distance").Contain("Translate(int point, int offset) => point + offset");

   [XF] public void later_items_follow_the_shifted_column_in_the_other_sproj_and_can_opt_out_individually() =>
      _the.Code.Must().Contain("Project(int sourceCoordinate, int distance);")
                      .Contain("Project(int sourceCoordinate, int distance) => sourceCoordinate * distance")
                      .Contain("Project(int sourceCoordinate, int shift) => sourceCoordinate * shift");

   [XF] public void an_override_and_its_abstract_base_change_together() =>
      _the.Code.Must().Contain("abstract int Compare(int first, int y);").Contain("override int Compare(int first, int y) => first.CompareTo(y)");

   [XF] public void the_answer_identifies_the_compiled_interface_that_keeps_its_parameter() =>
      _the.FromOverride.Must().Contain("Unchanged compiled member: System.Collections.Generic.IComparer.Compare (x)");

   [XF] public void duplicate_tuple_elements_stay_unnamed_even_for_the_implementation_with_a_different_spelling() =>
      _the.Code.Must().Contain("Same((sourceCoordinate, sourceCoordinate))");

   sealed record Observed(string Before, string Preview, string AfterPreview, string FromInterface, string Batch, string FromOverride, string Code);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var files = new[] { Interface, Local, Other, Calls, Base, Derived };
      var before = Code();
      var scale = At(Interface, "Scale", "pixel", "coordinate");
      var preview = Call(new { renames = new[] { scale }, dryRun = true });
      var afterPreview = Code();
      var fromInterface = Call(scale);
      Call(At(Other, "Reflect", "point", "position"));
      Call(At(Interface, "Crop", "pixel", "source", onlyHere: true));
      var batch = Call(new
      {
         renames = new[]
         {
            At(Interface, "Translate", "pixel", "offset"),
            At(Interface, "Project", "pixel", "sourceCoordinate"),
            At(Other, "Project", "offset", "shift", onlyHere: true)
         }
      });
      var fromOverride = Call(At(Derived, "Compare", "x", "first"));
      return new Observed(before, preview, afterPreview, fromInterface, batch, fromOverride, Code());

      string Code() => string.Join("\n", files.Select(it => File.ReadAllText(sandbox.PathOf(it))));
      string Call(object arguments) => sandbox.McpServer.CallTool("rename_symbol", arguments);

      object At(string file, string method, string parameter, string newName, bool onlyHere = false)
      {
         var filePath = sandbox.PathOf(file);
         var lines = File.ReadAllLines(filePath);
         var index = Array.FindIndex(lines, it => it.ContainsOrdinal(method + "("));
         var line = index + 1;
         var column = lines[index].IndexOfOrdinal(" " + parameter) + 2;
         return onlyHere ? new { filePath, line, column, newName, renameParameterInHierarchy = false }
                         : new { filePath, line, column, newName };
      }
   }
}
