using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>
///   An edit that a desktop Rider doesn't answer by the deadline, a second here: where the deadline's answer says it may
///   still land, by what the call names.
/// </summary>
public abstract class Where_the_answer_says_an_edit_still_being_applied_may_land : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   protected Where_the_answer_says_an_edit_still_being_applied_may_land()
   {
      Settings["answerWithinSeconds"] = 1;
      ((JArray)Catalog["tools"]!).Add(ATool.ThatEditsFiles(TheTool));
   }

   protected string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   protected abstract string TheTool { get; }
   protected abstract JObject TheEdit { get; }

   string WhereItMayLand => _answer.Text[(_answer.Text.IndexOf("It may still land, ", StringComparison.Ordinal) + "It may still land, ".Length)..];

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await DesktopRiders.Opens(TheSolution);
      DesktopRiders.HoldsItsAnswerTo(TheTool);
      _answer = await Call(TheTool, TheEdit);
   }

   public class for_a_batch_of_renames_by_name : Where_the_answer_says_an_edit_still_being_applied_may_land
   {
      protected override string TheTool => "rename_symbol";

      protected override JObject TheEdit => new()
      {
         ["solutionName"] = TheSolution,
         ["renames"] = new JArray(new JObject { ["symbolName"] = "Shapes.Circle", ["newName"] = "Disk" }, new JObject { ["symbolName"] = "Shapes.Square", ["newName"] = "Block" })
      };

      [XF] public void in_any_file_it_changes_such_as_those_that_declare_or_use_each_symbol() =>
         WhereItMayLand.Must().StartWith("in any file it changes, such as those that declare or use Shapes.Circle, Shapes.Square, at any time");
   }

   public class for_fixes_applied_to_a_files_project : Where_the_answer_says_an_edit_still_being_applied_may_land
   {
      protected override string TheTool => "apply_suggestions";

      protected override JObject TheEdit => new() { ["filePath"] = GitRepositories.FileIn(Repositories.Named), ["scope"] = "project", ["all"] = true };

      [XF] public void in_the_file_in_the_other_files_of_its_project_and_in_any_other_file_it_changes() =>
         WhereItMayLand.Must().StartWith("in Program.cs, and in the other files of its project, and in any other file it changes, at any time");
   }

   public class for_a_format_of_files : Where_the_answer_says_an_edit_still_being_applied_may_land
   {
      protected override string TheTool => "format_file";

      protected override JObject TheEdit => new() { ["filePaths"] = new JArray(GitRepositories.FileIn(Repositories.Named), GitRepositories.SolutionOf(Repositories.Named)) };

      [XF] public void in_the_files_it_names_and_in_any_other_file_it_changes() =>
         WhereItMayLand.Must().StartWith("in Program.cs, Solution.sln, and in any other file it changes, at any time");
   }
}
