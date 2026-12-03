using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

public class When_each_Rider_has_a_solution_open
{
   const string TheDesktopRidersSolution = @"C:\Dev\Desktop\Desktop.sln";
   const string ThePrivateRidersSolution = @"C:\Dev\Private\Private.slnx";

   readonly JObject _health = new PrimaryHealth(
      desktopRiders: ARidersHealth.Listing(new JObject { ["path"] = TheDesktopRidersSolution, ["indexing"] = false, ["pendingDiskChanges"] = 2 }),
      privateRider: ARidersHealth.Listing(new JObject { ["path"] = ThePrivateRidersSolution, ["indexing"] = false, ["pendingDiskChanges"] = 3 }),
      openingWorktrees: []).Json;

   [XF] public void it_lists_the_desktop_Rider_s_solution_first_then_the_private_Rider_s_each_saying_which_Rider_has_it_open() =>
      ListedSolution.In(_health).Must().SequenceEqual([new(TheDesktopRidersSolution, "desktopRider"), new(ThePrivateRidersSolution, "privateRider")]);

   [XF] public void it_counts_the_disk_changes_pending_in_both() => ((int)_health["pendingDiskChanges"]!).Must().Be(5);

   [XF] public void it_says_nothing_is_indexing_while_neither_is() => ((bool)_health["indexing"]!).Must().BeFalse();

   [XF] public void it_lists_no_worktree_as_opening() => _health["openingWorktrees"]!.Values<string>().Must().BeEmpty();
}
