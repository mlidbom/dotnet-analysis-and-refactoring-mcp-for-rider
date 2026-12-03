using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>
///   A rename by name, in the solution of a worktree Magnus's desktop Rider has open, which that Rider doesn't answer by
///   the deadline, a second here. The primary never ends a desktop Rider.
/// </summary>
public class When_an_edit_is_still_being_applied_in_a_desktop_Rider_at_the_deadline : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   public When_an_edit_is_still_being_applied_in_a_desktop_Rider_at_the_deadline()
   {
      Settings["answerWithinSeconds"] = 1;
      ((JArray)Catalog["tools"]!).Add(ATool.ThatEditsFiles("rename_symbol"));
   }

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await DesktopRiders.Opens(TheSolution);
      DesktopRiders.HoldsItsAnswerTo("rename_symbol");
      _answer = await Call("rename_symbol", new JObject { ["symbolName"] = "Shapes.Circle", ["newName"] = "Disk", ["solutionName"] = TheSolution });
   }

   /// <summary>The texts of the answer to a call naming the worktree's file, which the desktop Rider answers.</summary>
   Task<string[]> ACallForTheWorktree(JObject? more = null)
   {
      var arguments = new JObject { ["filePath"] = GitRepositories.FileIn(Repositories.Named), ["line"] = 1, ["column"] = 1 };
      arguments.Merge(more ?? []);
      return TextsOfTheAnswerTo("find_usages", arguments);
   }

   [XF] public void the_answer_says_it_may_still_land_in_the_files_that_declare_or_use_the_symbol_at_any_time_as_Royder_never_ends_an_ordinary_Rider() =>
      _answer.Must().Satisfy(it => it.IsError && it.Text.StartsWith("Rider began this edit and is still applying it")
                                && it.Text.Contains("It may still land, in any file it changes, such as those that declare or use Shapes.Circle, at any time: Royder never ends an ordinary Rider."));

   public class and_the_desktop_Rider_then_answers_that_it_renamed_the_symbol : When_an_edit_is_still_being_applied_in_a_desktop_Rider_at_the_deadline
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         DesktopRiders.AnswersTheHeldCall("rename_symbol", "Renamed sealed class Shapes.Circle to Disk.", isError: false);
      }

      public class and_the_next_call_for_the_worktree_is_made : and_the_desktop_Rider_then_answers_that_it_renamed_the_symbol
      {
         string[] _nextAnswer = null!;

         public override async ValueTask InitializeAsync()
         {
            await base.InitializeAsync();
            _nextAnswer = await TheFirstAnswerWithABlockAdded(() => ACallForTheWorktree());
         }

         [XF] public void its_answer_tells_in_a_block_of_its_own_what_the_desktop_Rider_answered() =>
            _nextAnswer[1].Must().Satisfy(it => it.StartsWith("What became of the rename_symbol call that Royder answered at ")
                                             && it.EndsWith(", while Rider was still applying its edit: Renamed sealed class Shapes.Circle to Disk."));

         [XF] public void the_private_Rider_is_not_ended() => PrivateRider.EndedAtOnce.Must().Be(0);
      }

      public class and_the_next_call_for_the_worktree_asks_for_the_JSON_form : and_the_desktop_Rider_then_answers_that_it_renamed_the_symbol
      {
         string[] _inTheJsonForm = null!;
         string[] _inTextAfterIt = null!;

         public override async ValueTask InitializeAsync()
         {
            await base.InitializeAsync();
            // The outcome is recorded a moment after the desktop Rider's answer.
            await Task.Delay(500);
            _inTheJsonForm = await ACallForTheWorktree(new JObject { ["format"] = "json" });
            _inTextAfterIt = await TheFirstAnswerWithABlockAdded(() => ACallForTheWorktree());
         }

         [XF] public void its_answer_tells_nothing_more_as_a_program_reads_it() => _inTheJsonForm.Must().HaveCount(1);

         [XF] public void the_next_answer_in_text_tells_it() => _inTextAfterIt[1].Must().StartWith("What became of the rename_symbol call");
      }
   }
}
