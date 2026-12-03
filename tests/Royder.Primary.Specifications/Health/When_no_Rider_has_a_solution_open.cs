using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>The primary's health while no desktop Rider runs and the private Rider has nothing open.</summary>
public class When_no_Rider_has_a_solution_open : APrimaryWithStandInRiders
{
   JObject _health = null!;

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      _health = await Health();
   }

   [XF] public void it_lists_no_solution() => ListedSolution.In(_health).Must().BeEmpty();

   [XF] public void it_says_nothing_is_indexing() => ((bool)_health["indexing"]!).Must().BeFalse();

   [XF] public void it_counts_no_pending_disk_change() => ((int)_health["pendingDiskChanges"]!).Must().Be(0);

   [XF] public void it_names_the_process_the_primary_runs_in() => ((int)_health["primary"]!["processId"]!).Must().Be(Environment.ProcessId);
}
