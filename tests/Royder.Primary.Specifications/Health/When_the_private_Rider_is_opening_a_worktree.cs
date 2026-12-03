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

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      var letTheOpensProceed = PrivateRider.HoldTheOpens();
      var opening = CallNamingAFileIn(Repositories.Named);
      try
      {
         await Until(() => PrivateRider.Opened.Length > 0, "the private Rider to begin opening the solution");
         _health = await Health();
      }
      finally
      {
         letTheOpensProceed();
         await opening;
      }
   }

   [XF] public void it_lists_the_worktree_as_opening() => _health["openingWorktrees"]!.Values<string>().Must().SequenceEqual([Repositories.Named]);

   [XF] public void it_says_something_is_indexing_though_no_solution_is_listed() => ((bool)_health["indexing"]!).Must().BeTrue();
}
