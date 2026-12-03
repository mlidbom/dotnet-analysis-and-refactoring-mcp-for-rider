using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>As for a moment when a desktop Rider opens a solution the private Rider has open, until it yields it.</summary>
public class When_both_Riders_list_one_solution_by_paths_that_differ_in_case
{
   const string AsTheDesktopRiderListsIt = @"C:\Dev\Shared\Shared.sln";

   readonly JObject _health = new PrimaryHealth(
      desktopRiders: ARidersHealth.Listing(new JObject { ["path"] = AsTheDesktopRiderListsIt, ["indexing"] = false }),
      privateRider: ARidersHealth.Listing(new JObject { ["path"] = @"c:\dev\shared\SHARED.SLN", ["indexing"] = false }),
      openingWorktrees: []).Json;

   [XF] public void it_lists_the_solution_once_as_the_desktop_Rider_s() =>
      ListedSolution.In(_health).Must().SequenceEqual([new(AsTheDesktopRiderListsIt, "desktopRider")]);
}
