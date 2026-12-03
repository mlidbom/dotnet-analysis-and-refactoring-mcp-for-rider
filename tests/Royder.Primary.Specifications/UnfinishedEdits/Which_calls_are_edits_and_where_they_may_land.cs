using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.Tools;
using Newtonsoft.Json.Linq;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>
///   <see cref="EditCall"/>, which the primary shares with the tools: which calls may change files on disk, by the
///   <c>_meta</c> of their tool's definition and their <c>dryRun</c>, and where the answer for one still being applied
///   says it may land.
/// </summary>
public class Which_calls_are_edits_and_where_they_may_land
{
   static readonly JObject AnEditToolsDefinition = new() { ["name"] = "rename_symbol", ["_meta"] = new JObject { [EditCall.EditsFilesKey] = true } };
   static readonly JObject AReadingToolsDefinition = new() { ["name"] = "find_usages", ["_meta"] = new JObject { ["anthropic/alwaysLoad"] = true } };

   [XF] public void a_call_of_a_tool_whose_definition_marks_it_as_editing_files_is_an_edit() =>
      EditCall.Of(AnEditToolsDefinition, new JObject { ["symbolName"] = "Circle" }).Must().NotBeNull();

   [XF] public void a_dry_run_of_it_is_no_edit() =>
      EditCall.Of(AnEditToolsDefinition, new JObject { ["symbolName"] = "Circle", ["dryRun"] = true }).Must().BeNull();

   [XF] public void a_call_of_a_tool_whose_definition_doesnt_mark_it_is_no_edit() =>
      EditCall.Of(AReadingToolsDefinition, new JObject { ["symbolName"] = "Circle" }).Must().BeNull();

   [XF] public void a_call_of_a_tool_no_catalog_has_is_no_edit() => EditCall.Of(null, new JObject { ["symbolName"] = "Circle" }).Must().BeNull();

   [XF] public void a_rename_by_name_may_land_in_the_files_that_declare_or_use_the_symbol() =>
      WhereItMayLand(new JObject { ["symbolName"] = "Shapes.Circle", ["newName"] = "Disk" })
        .Must().Be("in any file it changes, such as those that declare or use Shapes.Circle");

   [XF] public void a_rename_by_position_may_land_in_its_file_and_in_the_files_that_use_the_symbol_at_the_position() =>
      WhereItMayLand(new JObject { ["filePath"] = @"C:\Dev\Shapes\Circle.cs", ["line"] = 3, ["column"] = 14, ["newName"] = "Disk" })
        .Must().Be("in Circle.cs, and in any other file it changes, such as those that declare or use the symbol at Circle.cs:3:14");

   [XF] public void a_batch_of_renames_may_land_in_the_files_that_use_each_symbol_it_names() =>
      WhereItMayLand(new JObject { ["renames"] = new JArray(new JObject { ["symbolName"] = "Shapes.Circle" }, new JObject { ["symbolName"] = "Shapes.Square" }) })
        .Must().Be("in any file it changes, such as those that declare or use Shapes.Circle, Shapes.Square");

   [XF] public void fixes_applied_project_wide_may_land_in_the_other_files_of_the_project() =>
      WhereItMayLand(new JObject { ["filePath"] = @"C:\Dev\Shapes\Circle.cs", ["scope"] = "project", ["inspectionIds"] = "ArrangeNamespaceBody" })
        .Must().Be("in Circle.cs, and in the other files of its project, and in any other file it changes");

   static string WhereItMayLand(JObject arguments) => EditCall.Of(AnEditToolsDefinition, arguments)!.WhereItMayLand(Path.GetFileName);
}
