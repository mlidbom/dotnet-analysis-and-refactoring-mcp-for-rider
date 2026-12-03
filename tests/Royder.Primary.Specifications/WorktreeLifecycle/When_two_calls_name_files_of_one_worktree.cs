using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

public class When_two_calls_name_files_of_one_worktree : APrimaryWithStandInRiders
{
   ToolAnswer _second = null!;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      await CallNamingAFileIn(Repositories.Named);
      _second = await CallNamingAFileIn(Repositories.Named);
   }

   [XF] public void the_private_Rider_opens_its_solution_once() => PrivateRider.Opened.Must().SequenceEqual([TheSolution]);

   [XF] public void the_second_is_answered_by_the_private_Rider() =>
      _second.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {TheSolution}", IsError: false));
}
