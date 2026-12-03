using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>Magnus opens in his Rider a worktree an agent's calls had the private Rider open.</summary>
public class When_a_desktop_Rider_opens_a_worktree_the_private_Rider_has_open : APrimaryWithStandInRiders
{
   ToolAnswer _next = null!;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Named);
      await DesktopRiders.Opens(TheSolution);
      _next = await CallNamingAFileIn(Repositories.Named);
   }

   [XF] public void the_next_call_for_it_is_answered_by_the_desktop_Rider() =>
      _next.Must().Be(new ToolAnswer($"The desktop Rider answered find_usages for {TheSolution}", IsError: false));

   [XF] public void the_private_Rider_closes_its_project() =>
      PrivateRider.Closed.Must().SequenceEqual([new StandInPrivateRider.Closing(TheSolution, Discarded: false)]);
}
