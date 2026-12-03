using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>The primary's health while no desktop Rider listens and the private Rider has nothing open.</summary>
public class When_no_Rider_answers
{
   readonly JObject _health = new PrimaryHealth(desktopRiders: null, privateRider: null, openingWorktrees: []).Json;

   [XF] public void it_lists_no_solution() => ListedSolution.In(_health).Must().BeEmpty();

   [XF] public void it_says_nothing_is_indexing() => ((bool)_health["indexing"]!).Must().BeFalse();

   [XF] public void it_counts_no_pending_disk_change() => ((int)_health["pendingDiskChanges"]!).Must().Be(0);

   [XF] public void it_names_the_process_the_primary_runs_in() => ((int)_health["primary"]!["processId"]!).Must().Be(Environment.ProcessId);
}
