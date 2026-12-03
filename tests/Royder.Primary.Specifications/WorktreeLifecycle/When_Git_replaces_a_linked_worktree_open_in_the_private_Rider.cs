using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>
///   <c>git worktree remove</c>, then <c>git worktree add</c> at the same path: another registration of the worktree,
///   whose project the private Rider's settings for the old one must not be applied to.
/// </summary>
public class When_Git_replaces_a_linked_worktree_open_in_the_private_Rider : APrimaryWithStandInRiders
{
   protected override bool ChangesTheRepositories => true;
   ToolAnswer _next = null!;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Linked);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Linked);
      Repositories.RemoveTheLinkedWorktree();
      Repositories.AddTheLinkedWorktree();
      _next = await CallNamingAFileIn(Repositories.Linked);
   }

   [XF] public void the_private_Rider_closes_the_old_project_discarding_its_private_settings() =>
      PrivateRider.Closed.Must().SequenceEqual([new StandInPrivateRider.Closing(TheSolution, Discarded: true)]);

   [XF] public void the_private_Rider_opens_the_solution_again() => PrivateRider.Opened.Must().SequenceEqual([TheSolution, TheSolution]);

   [XF] public void the_next_call_is_answered_by_the_private_Rider() =>
      _next.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {TheSolution}", IsError: false));
}
