using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>Before the private Rider's backend has registered the worktree's solution, so that its health lists none.</summary>
public class When_the_private_Rider_is_opening_a_worktree
{
   const string TheWorktree = @"C:\Dev\Opening";

   readonly JObject _health = new PrimaryHealth(desktopRiders: null, privateRider: ARidersHealth.Listing(), openingWorktrees: [TheWorktree]).Json;

   [XF] public void it_lists_the_worktree_as_opening() => _health["openingWorktrees"]!.Values<string>().Must().SequenceEqual([TheWorktree]);

   [XF] public void it_says_something_is_indexing_though_no_solution_is_listed() => ((bool)_health["indexing"]!).Must().BeTrue();
}
