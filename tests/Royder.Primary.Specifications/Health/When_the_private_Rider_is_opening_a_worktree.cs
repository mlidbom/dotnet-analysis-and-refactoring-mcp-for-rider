using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>A call for a worktree had the private Rider open its solution, which it has yet to do.</summary>
public class When_the_private_Rider_is_opening_a_worktree : APrimaryWithStandInRiders
{
   JObject _health = null!;

   public When_the_private_Rider_is_opening_a_worktree() => Settings["answerWithinSeconds"] = 1;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      PrivateRider.HoldsTheOpens();
      await CallNamingAFileIn(Repositories.Named);
      _health = await Health();
   }

   [XF] public void it_lists_the_worktree_as_opening() => _health["openingWorktrees"]!.Values<string>().Must().SequenceEqual([Repositories.Named]);

   [XF] public void it_says_something_is_indexing_though_no_solution_is_listed() => ((bool)_health["indexing"]!).Must().BeTrue();
}
