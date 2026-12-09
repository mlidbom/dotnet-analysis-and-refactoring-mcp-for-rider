using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.LostConnections;

/// <summary>
///   A call in a worktree the private Rider has open, which the worktree's backend has received, and whose connection is
///   cut before the backend answers it: the call may still be running in the backend, and an edit may still land.
/// </summary>
/// <remarks>
///   Until 2026-12-07 the primary took every such worktree out of use: for 130 seconds every call for it was refused, as
///   having "active calls or is closing", and then it was opened again, cold, though its own backend had answered all
///   along.
/// </remarks>
public class When_the_connection_to_a_call_in_the_private_Rider_is_cut : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   protected string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   /// <summary>The tool of the call whose connection is cut.</summary>
   protected virtual string TheTool => "find_usages";

   /// <summary>Cuts the connection of the call the worktree's backend holds.</summary>
   protected virtual Task CutTheConnection()
   {
      PrivateRider.CutsTheConnectionOfTheHeldCall(TheTool);
      return Task.CompletedTask;
   }

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await Call("warm_worktree", new JObject { ["solutionPath"] = TheSolution });
      var received = PrivateRider.HoldsItsAnswerTo(TheTool);
      var call = Call(TheTool, new JObject { ["filePath"] = GitRepositories.FileIn(Repositories.Named), ["line"] = 1, ["column"] = 1, ["newName"] = "Renamed" });
      await received.WaitAsync(TimeSpan.FromSeconds(15));
      await CutTheConnection();
      _answer = await call;
   }

   [XF] public void the_answer_says_Royder_lost_its_connection_to_the_worktree_s_backend_while_it_ran_the_call() =>
      _answer.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal($"Royder lost its connection to Rider's backend for {Repositories.Named} while it ran this call: "));

   public class while_the_worktree_s_backend_still_serves_it : When_the_connection_to_a_call_in_the_private_Rider_is_cut
   {
      ToolAnswer _next = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _next = await CallNamingAFileIn(Repositories.Named);
      }

      [XF] public void the_answer_says_the_backend_still_serves_the_worktree_and_to_send_the_call_again() =>
         _answer.Text.Must().Satisfy(it => it.EndsWithOrdinal("The backend still serves the worktree: send the call again."));

      [XF] public void the_next_call_is_answered_by_the_same_backend() =>
         _next.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {TheSolution}", IsError: false));

      [XF] public void the_private_Rider_doesn_t_open_the_worktree_again() => PrivateRider.Opened.Must().SequenceEqual([TheSolution]);

      public class and_close_worktree_is_called_for_it : while_the_worktree_s_backend_still_serves_it
      {
         ToolAnswer _close = null!;

         public override async ValueTask InitializeAsync()
         {
            await base.InitializeAsync();
            _close = await Call("close_worktree", new JObject { ["solutionPath"] = TheSolution });
         }

         [XF] public void the_close_is_refused_saying_the_call_may_still_be_running_in_Rider_and_from_when_it_can_be_closed() =>
            _close.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal($"'{TheSolution}' may still be running find_usages in Rider, a call whose answer Royder lost at ")
                                     && it.Text.ContainsOrdinal(": it can be closed, and opened again, from "));

         [XF] public void the_private_Rider_doesn_t_close_it() => PrivateRider.Closed.Must().BeEmpty();
      }
   }

   public class while_the_worktree_s_backend_still_serves_it_and_the_call_is_an_edit : When_the_connection_to_a_call_in_the_private_Rider_is_cut
   {
      public while_the_worktree_s_backend_still_serves_it_and_the_call_is_an_edit() => ((JArray)Catalog["tools"]!).Add(ATool.ThatEditsFiles("rename_symbol"));

      protected override string TheTool => "rename_symbol";

      [XF] public void the_answer_says_the_edit_may_have_landed_or_may_still_land_in_the_files_it_names_and_to_check_them_before_sending_it_again() =>
         _answer.Text.Must().Satisfy(it => it.ContainsOrdinal("The backend still serves the worktree, and may still be applying the edit: it may have landed, or may still land, in Program.cs")
                                         && it.EndsWithOrdinal("Check them before sending it again."));
   }

   public class as_the_worktree_s_backend_ends : When_the_connection_to_a_call_in_the_private_Rider_is_cut
   {
      protected override Task CutTheConnection() => PrivateRider.EndsTheBackendOf(TheSolution);

      [XF] public void the_answer_says_the_backend_no_longer_answers_and_from_when_Royder_opens_the_worktree_again() =>
         _answer.Text.Must().Satisfy(it => it.ContainsOrdinal("The backend no longer answers, and the call may still be running there: Royder opens the worktree again from ")
                                         && it.EndsWithOrdinal("Send the call again then."));

      public class and_the_next_call_comes_before_then : as_the_worktree_s_backend_ends
      {
         ToolAnswer _next = null!;

         public override async ValueTask InitializeAsync()
         {
            await base.InitializeAsync();
            _next = await CallNamingAFileIn(Repositories.Named);
         }

         [XF] public void it_is_refused_saying_the_call_may_still_be_running_in_Rider_and_from_when_the_worktree_can_be_opened_again() =>
            _next.Must().Satisfy(it => it.IsError && it.Text.StartsWithOrdinal($"'{TheSolution}' may still be running find_usages in Rider, a call whose answer Royder lost at ")
                                    && it.Text.EndsWithOrdinal("so send the call again then."));

         [XF] public void the_private_Rider_doesn_t_open_the_worktree_again_yet() => PrivateRider.Opened.Must().SequenceEqual([TheSolution]);
      }

      public class and_the_next_call_comes_once_the_call_can_t_be_running_any_more : as_the_worktree_s_backend_ends
      {
         ToolAnswer _next = null!;

         public override async ValueTask InitializeAsync()
         {
            await base.InitializeAsync();
            Clock.MovesAhead(TimeSpan.FromSeconds(131));
            _next = await CallNamingAFileIn(Repositories.Named);
         }

         [XF] public void it_is_answered_by_the_worktree_s_new_backend() =>
            _next.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {TheSolution}", IsError: false));

         [XF] public void the_private_Rider_closes_the_worktree_and_opens_it_again() =>
            new { PrivateRider.Closed, PrivateRider.Opened }.Must().Satisfy(it => it.Closed.SequenceEqual([new(TheSolution, Discarded: false)])
                                                                               && it.Opened.SequenceEqual([TheSolution, TheSolution]));
      }
   }
}
