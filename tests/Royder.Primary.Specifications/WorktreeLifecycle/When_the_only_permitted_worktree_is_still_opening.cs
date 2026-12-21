using Compze.Must;
using Compze.SystemBX;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>Rider has yet to return a backend for the first worktree when another call needs a second.</summary>
public class When_the_only_permitted_worktree_is_still_opening : APrimaryWithStandInRiders
{
   ToolAnswer _second = null!;
   ToolAnswer _first = null!;

   public When_the_only_permitted_worktree_is_still_opening() => Settings["maxPrivateWorktrees"] = 1;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      var release = PrivateRider.HoldTheOpens();
      var opening = CallNamingAFileIn(Repositories.Named);
      try
      {
         await Until(() => PrivateRider.Opened.Length == 1, "the private Rider to start opening the first worktree");
         _second = await CallNamingAFileIn(Repositories.Linked).WaitAsync(TimeSpan.FromSeconds(5));
      }
      finally { release(); }
      _first = await opening;
   }

   [XF] public void the_second_request_is_rejected_without_waiting_for_the_first() =>
      _second.Must().Satisfy(it => it.IsError && it.Text.ContainsOrdinal("at most 1 worktree"));

   [XF] public void the_first_open_finishes_normally() => _first.IsError.Must().BeFalse();

   [XF] public void only_the_first_worktree_opens() => PrivateRider.Opened.Must().SequenceEqual([GitRepositories.SolutionOf(Repositories.Named)]);
}
