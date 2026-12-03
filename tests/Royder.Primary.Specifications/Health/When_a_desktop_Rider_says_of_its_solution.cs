using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Health;

/// <summary>Whether the primary's health says something is indexing, by what a desktop Rider's row of its one solution says.</summary>
public class When_a_desktop_Rider_says_of_its_solution : APrimaryWithStandInRiders
{
   bool _somethingIsIndexing;

   /// <summary>The desktop Rider's row of the solution, which each context changes.</summary>
   protected JObject Row { get; } = new() { ["indexing"] = false };

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await DesktopRiders.Opens(GitRepositories.SolutionOf(Repositories.Cloned), Row);
      _somethingIsIndexing = (bool)(await Health())["indexing"]!;
   }

   [XF] public void that_it_is_not_indexing_the_health_says_nothing_is() => _somethingIsIndexing.Must().BeFalse();

   public class that_it_is_indexing : When_a_desktop_Rider_says_of_its_solution
   {
      public that_it_is_indexing() => Row["indexing"] = true;

      [XF] public void the_health_says_something_is_indexing() => _somethingIsIndexing.Must().BeTrue();
   }

   public class nothing_of_whether_it_is_indexing : When_a_desktop_Rider_says_of_its_solution
   {
      public nothing_of_whether_it_is_indexing() => Row.Remove("indexing");

      [XF] public void the_health_says_something_is_indexing() => _somethingIsIndexing.Must().BeTrue();
   }

   public class that_its_health_failed_though_it_is_not_indexing : When_a_desktop_Rider_says_of_its_solution
   {
      public that_its_health_failed_though_it_is_not_indexing() => Row["healthFailed"] = "The solution's state could not be read.";

      [XF] public void the_health_says_something_is_indexing() => _somethingIsIndexing.Must().BeTrue();
   }
}
