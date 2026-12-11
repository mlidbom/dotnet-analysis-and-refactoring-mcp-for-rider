using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;
using Royder.Primary.Specifications.Harness.StandIns;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

/// <summary>
///   As when a branch renames or deletes the solution while the worktree stays: the private Rider refuses to save a
///   project whose solution file is gone. Until 2026-12-11 the primary asked it to, every few seconds, for hours.
/// </summary>
public class When_the_solution_file_of_a_worktree_open_in_the_private_Rider_is_deleted : APrimaryWithStandInRiders
{
   protected override bool ChangesTheRepositories => true;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Named);
      File.Delete(TheSolution);
      await Until(() => !PrivateRider.Running, "the project to close, and the private Rider to stop");
   }

   [XF] public void the_private_Rider_closes_its_project_once_discarding_its_private_settings_without_waiting_for_the_idle_time() =>
      PrivateRider.Closed.Must().SequenceEqual([new StandInPrivateRider.Closing(TheSolution, Discarded: true)]);
}
