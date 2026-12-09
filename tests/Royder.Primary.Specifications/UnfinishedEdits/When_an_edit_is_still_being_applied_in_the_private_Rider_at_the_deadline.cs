using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.Tools;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>
///   A rename at a position in a worktree the private Rider has open, which the private Rider doesn't answer by the
///   deadline, a second here, as Rider still applying an edit doesn't: on 2026-12-02 one hung four minutes on Rider's
///   main thread. The tools cancel an edit Rider hasn't begun by the time left, so the primary knows Rider began it.
/// </summary>
public class When_an_edit_is_still_being_applied_in_the_private_Rider_at_the_deadline : A_call_held_past_the_answer_deadline
{
   ToolAnswer _answer = null!;

   public When_an_edit_is_still_being_applied_in_the_private_Rider_at_the_deadline()
   {
      ((JArray)Catalog["tools"]!).Add(ATool.ThatEditsFiles("rename_symbol"));
   }

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   /// <summary>The edit's arguments: a rename of the symbol at the first line and column of the worktree's file.</summary>
   protected virtual JObject TheEdit => new() { ["filePath"] = GitRepositories.FileIn(Repositories.Named), ["line"] = 1, ["column"] = 1, ["newName"] = "Renamed" };

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await WarmTheNamedWorktree();
      _answer = await CallHeldBy(PrivateRider, "rename_symbol", TheEdit);
   }

   [XF] public void the_answer_says_Rider_began_it_and_it_may_still_land_in_the_file_it_names_and_in_any_other_it_changes_such_as_those_that_use_the_symbol() =>
      _answer.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal("Rider began this edit and is still applying it")
                                && it.Text.ContainsOrdinal("It may still land, in Program.cs, and in any other file it changes, such as those that declare or use the symbol at Program.cs:1:1"));

   [XF] public void the_answer_says_Royder_ends_its_private_Rider_if_Rider_is_still_applying_it_then_so_that_none_of_it_can_land_later() =>
      _answer.Text.Must().Contain("if Rider is still applying it then, Royder ends its private Rider, and the edit with it, so that none of it can land later");

   [XF] public void the_call_sent_to_the_private_Rider_gives_the_tools_the_time_left_of_the_deadline() =>
      PrivateRider.MetaOfTheCalls.Last()[CallersDeadline.MetaKey]!.Value<double>().Must().Satisfy(it => it > 0 && it <= 1);

   public class but_it_is_a_dry_run : When_an_edit_is_still_being_applied_in_the_private_Rider_at_the_deadline
   {
      protected override JObject TheEdit
      {
         get
         {
            var dryRun = base.TheEdit;
            dryRun["dryRun"] = true;
            return dryRun;
         }
      }

      [XF] public void it_is_answered_as_any_call_Rider_hasnt_answered_yet() =>
         _answer.Must().Be(new ToolAnswer("Rider has not answered within 1 seconds, and MCP clients give up soon after. The call goes on in Rider: retry it in a minute.", IsError: true));
   }

   public class and_the_tools_answer_that_Rider_is_still_applying_it : When_an_edit_is_still_being_applied_in_the_private_Rider_at_the_deadline
   {
      string[] _nextAnswer = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         PrivateRider.AnswersTheHeldCall("rename_symbol", "Rider began this edit and is still applying it, 120 s after Royder took up the call.", isError: true,
                                         new JObject { [EditCall.UnfinishedKey] = EditCall.StillBeingApplied });
         await Until(() => PrivateRider.EndedAtOnce > 0, "the primary to end the private Rider at once");
         _nextAnswer = await TheFirstAnswerWithABlockAdded(() => TextsOfTheAnswerTo("find_usages", new JObject { ["filePath"] = GitRepositories.FileIn(Repositories.Named), ["line"] = 1, ["column"] = 1 }));
         await WarmTheNamedWorktree();
      }

      [XF] public void the_primary_ends_the_private_Rider_at_once() => PrivateRider.EndedAtOnce.Must().Be(1);

      [XF] public void the_next_answer_for_the_worktree_tells_in_a_block_of_its_own_that_the_edit_was_cancelled_with_the_private_Rider_and_none_of_it_landed() =>
         _nextAnswer.Must().Satisfy(it => it.Length == 2
                                       && it[1].StartsWithOrdinal("What became of the rename_symbol call that Royder answered at ")
                                       && it[1].ContainsOrdinal("Cancelled: Rider was still applying this edit")
                                       && it[1].ContainsOrdinal("so Royder ended its private Rider, and the edit with it")
                                       && it[1].ContainsOrdinal("No file in the worktree was written since the edit was sent: none of it landed."));

      [XF] public void the_worktree_is_opened_again_in_the_private_Rider() => PrivateRider.Opened.Must().SequenceEqual([TheSolution, TheSolution]);

      public class and_another_call_for_the_worktree_follows : and_the_tools_answer_that_Rider_is_still_applying_it
      {
         string[] _answerAfter = null!;

         public override async ValueTask InitializeAsync()
         {
            await base.InitializeAsync();
            _answerAfter = await TextsOfTheAnswerTo("find_usages", new JObject { ["filePath"] = GitRepositories.FileIn(Repositories.Named), ["line"] = 1, ["column"] = 1 });
         }

         [XF] public void its_answer_doesnt_tell_it_again() => _answerAfter.Must().SequenceEqual([$"The private Rider answered find_usages for {TheSolution}"]);
      }
   }
}
