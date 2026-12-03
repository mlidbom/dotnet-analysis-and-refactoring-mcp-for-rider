using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WorktreeLifecycle;

public class When_warm_worktree_is_called_for_a_trusted_worktree : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      _answer = await Call("warm_worktree", new JObject { ["solutionPath"] = TheSolution });
   }

   [XF] public void it_is_answered_that_the_solution_is_ready() => _answer.Must().Be(new ToolAnswer($"Ready: {TheSolution}", IsError: false));

   [XF] public void the_private_Rider_opens_the_solution() => PrivateRider.Opened.Must().SequenceEqual([TheSolution]);
}
