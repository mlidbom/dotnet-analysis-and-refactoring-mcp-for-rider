using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>
///   <c>close_worktree</c>, which ClaudeTooling's <c>worktree remove</c> calls before it removes a worktree, telling its
///   answers apart by how they begin.
/// </summary>
public class When_close_worktree_is_called : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   /// <summary>What the context has the Riders open before the call.</summary>
   protected virtual Task BeforeTheCall() => Task.CompletedTask;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await BeforeTheCall();
      _answer = await Call("close_worktree", new JObject { ["solutionPath"] = TheSolution });
   }

   [XF] public void for_a_trusted_worktree_with_no_project_open_it_is_answered_there_is_nothing_to_close() =>
      _answer.Must().Be(new ToolAnswer($"Nothing to close: Royder has no project open for {TheSolution}", IsError: false));

   public class for_a_worktree_open_in_the_private_Rider : When_close_worktree_is_called
   {
      protected override Task BeforeTheCall() => CallNamingAFileIn(Repositories.Named);

      [XF] public void it_is_answered_Closed_once_its_backend_and_the_processes_that_backend_started_have_exited() =>
         _answer.Must().Be(new ToolAnswer($"Closed: {TheSolution}. Its Rider backend and the processes that backend started have exited.", IsError: false));

      [XF] public void the_private_Rider_closes_the_project_keeping_its_private_settings() =>
         PrivateRider.Closed.Must().SequenceEqual([new StandInPrivateRider.Closing(TheSolution, Discarded: false)]);

      [XF] public void the_private_Rider_stops_with_its_last_project_closed() => PrivateRider.Running.Must().BeFalse();
   }

   /// <summary>Its close cancels the warm-up, which closes the project it opened as it ends.</summary>
   public class for_a_worktree_whose_solution_the_private_Rider_is_still_warming_up : When_close_worktree_is_called
   {
      Task<ToolAnswer> _warming = null!;

      public for_a_worktree_whose_solution_the_private_Rider_is_still_warming_up() => PrivateRider.AsItReportsTheRow = row =>
      {
         row["indexing"] = true;
         return row;
      };

      protected override async Task BeforeTheCall()
      {
         _warming = Call("warm_worktree", new JObject { ["solutionPath"] = TheSolution });
         await Until(() => PrivateRider.HealthPolls >= 2, "the warm-up to wait for Rider to finish indexing the solution");
      }

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         await _warming;
      }

      [XF] public void it_is_answered_Closed_once_its_backend_and_the_processes_that_backend_started_have_exited() =>
         _answer.Must().Be(new ToolAnswer($"Closed: {TheSolution}. Its Rider backend and the processes that backend started have exited.", IsError: false));

      [XF] public void the_private_Rider_closes_the_project_keeping_its_private_settings() =>
         PrivateRider.Closed.Must().SequenceEqual([new StandInPrivateRider.Closing(TheSolution, Discarded: false)]);
   }

   /// <summary>Its close cancels the warm-up, which closes the project it opened as it ends.</summary>
   public class for_a_worktree_whose_solution_the_private_Rider_is_still_opening : When_close_worktree_is_called
   {
      Task<ToolAnswer> _warming = null!;

      public for_a_worktree_whose_solution_the_private_Rider_is_still_opening() => PrivateRider.HoldTheOpens();

      protected override async Task BeforeTheCall()
      {
         _warming = Call("warm_worktree", new JObject { ["solutionPath"] = TheSolution });
         await Until(() => PrivateRider.Opened.Length > 0, "the private Rider to begin opening the solution");
      }

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         await _warming;
      }

      [XF] public void it_is_answered_Closed_once_its_backend_and_the_processes_that_backend_started_have_exited() =>
         _answer.Must().Be(new ToolAnswer($"Closed: {TheSolution}. Its Rider backend and the processes that backend started have exited.", IsError: false));

      [XF] public void the_private_Rider_closes_the_project_keeping_its_private_settings() =>
         PrivateRider.Closed.Must().SequenceEqual([new StandInPrivateRider.Closing(TheSolution, Discarded: false)]);
   }

   public class for_a_solution_a_desktop_Rider_has_open : When_close_worktree_is_called
   {
      protected override Task BeforeTheCall() => DesktopRiders.Opens(TheSolution);

      [XF] public void it_is_refused_as_the_desktop_Rider_s() => _answer.Must().Be(new ToolAnswer("This solution belongs to an ordinary Rider.", IsError: true));
   }
}
