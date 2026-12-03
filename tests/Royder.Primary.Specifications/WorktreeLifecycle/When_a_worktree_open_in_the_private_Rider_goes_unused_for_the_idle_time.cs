using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>The idle time, <c>idleSeconds</c>, is a second here: the primary looks for idle projects once a second.</summary>
public class When_a_worktree_open_in_the_private_Rider_goes_unused_for_the_idle_time : APrimaryWithStandInRiders
{
   public When_a_worktree_open_in_the_private_Rider_goes_unused_for_the_idle_time() => Settings["idleSeconds"] = 1;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Named);
      await Until(() => PrivateRider.Closed.Length > 0 && !PrivateRider.Running, "the idle project to close, and the private Rider to stop");
   }

   [XF] public void the_private_Rider_closes_its_project_keeping_its_private_settings() =>
      PrivateRider.Closed.Must().SequenceEqual([new StandInPrivateRider.Closing(TheSolution, Discarded: false)]);
}
