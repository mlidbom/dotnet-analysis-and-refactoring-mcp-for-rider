using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>
///   A desktop Rider has a solution open, with two disk changes it has yet to take in, and the private Rider another,
///   which a call opened, with three.
/// </summary>
public class When_each_Rider_has_a_solution_open : APrimaryWithStandInRiders
{
   JObject _health = null!;

   string TheDesktopRidersSolution => GitRepositories.SolutionOf(Repositories.Cloned);
   string ThePrivateRidersSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await DesktopRiders.Opens(TheDesktopRidersSolution, new JObject { ["indexing"] = false, ["pendingDiskChanges"] = 2 });
      PrivateRider.AsItReportsTheRow = row =>
      {
         row["pendingDiskChanges"] = 3;
         return row;
      };
      await CallNamingAFileIn(Repositories.Named);
      _health = await Health();
   }

   [XF] public void it_lists_the_desktop_Rider_s_solution_first_then_the_private_Rider_s_each_saying_which_Rider_has_it_open() =>
      ListedSolution.In(_health).Must().SequenceEqual([new(TheDesktopRidersSolution, "desktopRider"), new(ThePrivateRidersSolution, "privateRider")]);

   [XF] public void it_counts_the_disk_changes_pending_in_both() => ((int)_health["pendingDiskChanges"]!).Must().Be(5);

   [XF] public void it_says_nothing_is_indexing_while_neither_is() => ((bool)_health["indexing"]!).Must().BeFalse();

   [XF] public void it_lists_no_worktree_as_opening() => _health["openingWorktrees"]!.Values<string>().Must().BeEmpty();
}
