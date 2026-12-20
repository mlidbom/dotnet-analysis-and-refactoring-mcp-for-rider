using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>Two backends fill the configured limit even though the cluster has more ports.</summary>
public class When_the_private_Rider_reaches_its_worktree_limit : APrimaryWithStandInRiders
{
   public When_the_private_Rider_reaches_its_worktree_limit() => Settings["maxPrivateWorktrees"] = 2;

   string First => GitRepositories.SolutionOf(Repositories.Named);
   string Second => GitRepositories.SolutionOf(Repositories.Linked);
   string Third => GitRepositories.SolutionOf(Repositories.Cloned);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Named);
      await CallNamingAFileIn(Repositories.Linked);
   }

   public class after_another_call_in_the_first_worktree : When_the_private_Rider_reaches_its_worktree_limit
   {
      ToolAnswer _answer = null!;
      bool _secondStillOpen;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         await CallNamingAFileIn(Repositories.Named);
         PrivateRider.WhileOpening = _ =>
         {
            _secondStillOpen = PrivateRider.HasABackendFor(Second);
            return Task.CompletedTask;
         };
         _answer = await CallNamingAFileIn(Repositories.Cloned);
      }

      [XF] public void the_least_recently_used_backend_has_exited_before_the_next_open() => _secondStillOpen.Must().BeFalse();

      [XF] public void only_the_second_worktree_closed_and_its_private_settings_were_preserved() =>
         PrivateRider.Closed.Must().SequenceEqual([new(Second, Discarded: false)]);

      [XF] public void each_worktree_opened_once() => PrivateRider.Opened.Must().SequenceEqual([First, Second, Third]);

      [XF] public void the_third_worktree_serves_the_call() =>
         _answer.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {Third}", IsError: false));
   }

   public class while_the_first_worktree_still_has_a_call_in_flight : When_the_private_Rider_reaches_its_worktree_limit
   {
      ToolAnswer _held = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         var received = PrivateRider.HoldsItsAnswerTo("find_usages");
         var call = CallNamingAFileIn(Repositories.Named);
         await received.WaitAsync(TimeSpan.FromSeconds(15));
         await CallNamingAFileIn(Repositories.Cloned);
         PrivateRider.AnswersTheHeldCall("find_usages", "Finished", isError: false);
         _held = await call;
      }

      [XF] public void only_the_idle_worktree_closes() => PrivateRider.Closed.Must().SequenceEqual([new(Second, Discarded: false)]);

      [XF] public void the_active_backend_finishes_its_call() => _held.Must().Be(new ToolAnswer("Finished", IsError: false));
   }

   public class while_both_worktrees_have_calls_in_flight : When_the_private_Rider_reaches_its_worktree_limit
   {
      ToolAnswer _answer = null!;

      public while_both_worktrees_have_calls_in_flight() =>
         ((JArray)Catalog["tools"]!).Add(ATool.WithASolutionSelector("get_symbol_info", "Read a symbol."));

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         var received = Task.WhenAll(PrivateRider.HoldsItsAnswerTo("find_usages"), PrivateRider.HoldsItsAnswerTo("get_symbol_info"));
         var first = CallNamingAFileIn(Repositories.Named);
         var second = Call("get_symbol_info", new JObject { ["solutionName"] = Second });
         await received.WaitAsync(TimeSpan.FromSeconds(15));
         try { _answer = await CallNamingAFileIn(Repositories.Cloned).WaitAsync(TimeSpan.FromSeconds(5)); }
         finally { PrivateRider.AnswersItsHeldCalls(); }
         await Task.WhenAll(first, second);
      }

      [XF] public void the_rejection_explains_the_limit() => _answer.Must().Satisfy(it =>
         it.IsError && it.Text.ContainsOrdinal("at most 2 worktrees at a time and all are in use"));

      [XF] public void it_lists_both_solutions() => _answer.Text.Must().Satisfy(it => it.ContainsOrdinal(First) && it.ContainsOrdinal(Second));

      [XF] public void it_says_when_to_retry_and_what_the_caller_can_close() =>
         _answer.Text.Must().Contain("Retry in a minute or use close_worktree on a worktree you own.");

      [XF] public void no_backend_starts_for_the_third_worktree() => PrivateRider.Opened.Must().SequenceEqual([First, Second]);

      [XF] public void neither_worktree_closes() => PrivateRider.Closed.Must().BeEmpty();
   }

   public class when_closing_the_idle_worktree_fails : When_the_private_Rider_reaches_its_worktree_limit
   {
      ToolAnswer _answer = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         PrivateRider.FailsToCloseBecause = "Still waiting for the backend to exit.";
         _answer = await CallNamingAFileIn(Repositories.Cloned);
         PrivateRider.FailsToCloseBecause = null;
      }

      [XF] public void the_failure_reaches_the_caller() =>
         _answer.Must().Be(new ToolAnswer("Still waiting for the backend to exit.", IsError: true));

      [XF] public void a_failed_close_releases_no_capacity() => PrivateRider.Opened.Must().SequenceEqual([First, Second]);

      [XF] public void no_second_worktree_is_closed_for_the_same_request() =>
         PrivateRider.Closed.Must().SequenceEqual([new(First, Discarded: false)]);
   }
}
