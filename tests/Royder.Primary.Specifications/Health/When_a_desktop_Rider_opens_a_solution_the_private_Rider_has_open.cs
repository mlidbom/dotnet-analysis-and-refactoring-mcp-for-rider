using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>
///   Both Riders list the solution, by paths that differ in case, until the next call for the worktree has the private
///   Rider close it.
/// </summary>
public class When_a_desktop_Rider_opens_a_solution_the_private_Rider_has_open : APrimaryWithStandInRiders
{
   JObject _health = null!;

   string AsTheDesktopRiderListsIt => GitRepositories.SolutionOf(Repositories.Named).ToUpperInvariant();

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Named);
      await DesktopRiders.Opens(AsTheDesktopRiderListsIt);
      _health = await Health();
   }

   [XF] public void it_lists_the_solution_once_as_the_desktop_Rider_s() =>
      ListedSolution.In(_health).Must().SequenceEqual([new(AsTheDesktopRiderListsIt, "desktopRider")]);
}
