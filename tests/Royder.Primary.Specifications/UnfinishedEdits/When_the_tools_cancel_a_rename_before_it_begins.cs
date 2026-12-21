using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.Tools;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

public abstract class When_the_tools_cancel_a_rename_before_it_begins : APrimaryWithStandInRiders
{
   const string DialogWarning = "Nothing was changed. Rider's frontend isn't answering requests to rescan files. It may be showing a dialog.";

   protected When_the_tools_cancel_a_rename_before_it_begins() => ((JArray)Catalog["tools"]!).Add(ATool.ThatEditsFiles("rename_symbol"));

   string Solution => GitRepositories.SolutionOf(Repositories.Named);

   async Task<ToolAnswer> CancelledBy(AStandInRider rider, bool frontendNotAnswering)
   {
      var received = rider.HoldsItsAnswerTo("rename_symbol");
      var calling = Call("rename_symbol", new JObject { ["solutionName"] = Solution, ["symbolName"] = "Shapes.Circle", ["newName"] = "Disk" });
      await received.WaitAsync(TimeSpan.FromSeconds(15));
      var meta = new JObject { [EditCall.UnfinishedKey] = EditCall.CancelledBeforeItBegan };
      if(frontendNotAnswering) meta[EditCall.FrontendNotAnsweringKey] = true;
      rider.AnswersTheHeldCall("rename_symbol", frontendNotAnswering ? DialogWarning : "Try again in a minute.", isError: true, meta);
      return await calling;
   }

   public class because_the_private_Riders_frontend_answered_no_rescan : When_the_tools_cancel_a_rename_before_it_begins
   {
      ToolAnswer _answer = null!;
      ToolAnswer _next = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _answer = await CancelledBy(PrivateRider, frontendNotAnswering: true);
         _next = await Call("warm_worktree", new JObject { ["solutionPath"] = Solution });
      }

      [XF] public void the_primary_ends_the_private_Rider_at_once() => PrivateRider.EndedAtOnce.Must().Be(1);

      [XF] public void the_error_says_what_happened_and_how_to_continue() =>
         _answer.Must().Satisfy(it => it.IsError && it.Text.ContainsOrdinal("nothing was changed")
                                 && it.Text.ContainsOrdinal("Royder ended its private Rider because its frontend had stopped answering")
                                 && it.Text.ContainsOrdinal("next call opens the worktree again, cold"));

      [XF] public void the_next_call_opens_the_worktree_again() => PrivateRider.Opened.Must().SequenceEqual([Solution, Solution]);
      [XF] public void the_next_call_succeeds() => _next.Must().Be(new ToolAnswer($"Ready: {Solution}", IsError: false));
   }

   public class and_the_private_Rider_takes_past_the_deadline_to_end : When_the_tools_cancel_a_rename_before_it_begins
   {
      ToolAnswer _answer = null!;
      ToolAnswer _during = null!;
      string[] _next = null!;

      public and_the_private_Rider_takes_past_the_deadline_to_end() => Settings["answerWithinSeconds"] = 2;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         await Call("warm_worktree", new JObject { ["solutionPath"] = Solution });
         var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
         PrivateRider.WhileEndingAtOnce = release.Task;
         try
         {
            _answer = await CancelledBy(PrivateRider, frontendNotAnswering: true);
            _during = await CallNamingAFileIn(Repositories.Named);
         }
         finally { release.SetResult(); }
         _next = await TheFirstAnswerWithABlockAdded(() => TextsOfTheAnswerTo("find_usages", new JObject { ["solutionName"] = Solution }));
      }

      [XF] public void the_deadline_answer_says_the_edit_never_began_and_Royder_is_ending_the_private_Rider() =>
         _answer.Must().Satisfy(it => it.IsError && it.Text.ContainsOrdinal("nothing was changed") && it.Text.ContainsOrdinal("Royder is ending its private Rider"));

      [XF] public void another_call_is_not_sent_to_the_dying_backend() =>
         _during.Must().Satisfy(it => it.IsError && it.Text.ContainsOrdinal("Royder is ending its private Rider. Nothing was sent."));

      [XF] public void the_next_answer_after_it_ended_says_so() =>
         _next[1].Must().Satisfy(it => it.StartsWithOrdinal("What became of the rename_symbol call") && it.ContainsOrdinal("Royder ended its private Rider"));
   }

   public class because_a_desktop_Riders_frontend_answered_no_rescan : When_the_tools_cancel_a_rename_before_it_begins
   {
      ToolAnswer _answer = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         await DesktopRiders.Opens(Solution);
         _answer = await CancelledBy(DesktopRiders, frontendNotAnswering: true);
      }

      [XF] public void the_primary_relays_the_dialog_warning() => _answer.Must().Be(new ToolAnswer(DialogWarning, IsError: true));
      [XF] public void the_primary_leaves_its_private_Rider_alone() => PrivateRider.EndedAtOnce.Must().Be(0);
   }

   public class while_the_private_Riders_frontend_is_answering : When_the_tools_cancel_a_rename_before_it_begins
   {
      ToolAnswer _answer = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _answer = await CancelledBy(PrivateRider, frontendNotAnswering: false);
      }

      [XF] public void the_primary_relays_the_retry_advice() => _answer.Must().Be(new ToolAnswer("Try again in a minute.", IsError: true));
      [XF] public void the_private_Rider_keeps_running() => PrivateRider.EndedAtOnce.Must().Be(0);
   }
}
