using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>Rider refuses the first cleanup and the next maintenance attempt.</summary>
public class When_cleanup_of_a_failed_open_keeps_failing : APrimaryWithStandInRiders
{
   int _attempts;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      PrivateRider.FailsToOpenBecause = "No backend answered.";
      PrivateRider.FailsToCloseBecause = "Cannot identify its backend.";
      await CallNamingAFileIn(Repositories.Named);
      Clock.MovesAhead(TimeSpan.FromSeconds(16));
      await Until(() => PrivateRider.Closed.Length >= 2, "the maintenance to retry after 15 seconds");
      Clock.MovesAhead(TimeSpan.FromSeconds(16));
      await Task.Delay(TimeSpan.FromSeconds(2));
      _attempts = PrivateRider.Closed.Length;
      PrivateRider.FailsToCloseBecause = null;
   }

   [XF] public void the_next_retry_waits_longer_than_the_first() => _attempts.Must().Be(2);

   [XF] public void the_warning_is_logged_only_once() =>
      Warnings.Messages.Single().Must().Contain("Cannot identify its backend.");

   public class and_the_retry_time_comes : When_cleanup_of_a_failed_open_keeps_failing
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Clock.MovesAhead(TimeSpan.FromSeconds(31));
         await Until(() => !PrivateRider.Running, "the maintenance to finish cleanup");
      }

      [XF] public void maintenance_closes_it() => PrivateRider.Closed.Length.Must().Be(3);
   }

   public class and_a_close_is_requested_before_the_next_retry : When_cleanup_of_a_failed_open_keeps_failing
   {
      ToolAnswer _answer = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _answer = await Call("close_worktree", new JObject { ["solutionPath"] = GitRepositories.SolutionOf(Repositories.Named) });
      }

      [XF] public void the_close_goes_ahead_at_once() => _answer.Text.Must().StartWith("Closed:");
   }
}
