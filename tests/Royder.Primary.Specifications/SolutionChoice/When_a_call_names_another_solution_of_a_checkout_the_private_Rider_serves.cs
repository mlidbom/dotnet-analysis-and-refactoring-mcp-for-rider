using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.SolutionChoice;

/// <summary>
///   The private Rider serves a checkout one solution at a time, and a call naming another of its solutions doesn't
///   switch it: a main checkout whose aigents name different solutions, such as Compze's twenty, would open one after
///   the other again and again. The refusal says which solution the checkout serves, and what to do.
/// </summary>
public class When_a_call_names_another_solution_of_a_checkout_the_private_Rider_serves : ACheckoutWithTwoSolutions
{
   ToolAnswer _answer = null!;

   public class that_it_has_open : When_a_call_names_another_solution_of_a_checkout_the_private_Rider_serves
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         await Call("warm_worktree", new JObject { ["solutionPath"] = TheRootSolution });
         _answer = await CallNamingAFileOfTheServer(solution: TheServerSolution);
      }

      [XF] public void it_is_refused_saying_the_worktree_serves_that_one_and_to_name_it_or_close_it_first() =>
         _answer.Must().Be(RefusedWhileTheCheckoutServes(TheRootSolution, TheServerSolution, opening: false));

      [XF] public void the_private_Rider_opens_no_other_solution() => PrivateRider.Opened.Must().SequenceEqual([TheRootSolution]);

      [XF] public void the_private_Rider_keeps_the_solution_it_serves_open() => PrivateRider.Closed.Must().BeEmpty();
   }

   public class that_it_is_opening : When_a_call_names_another_solution_of_a_checkout_the_private_Rider_serves
   {
      /// <summary>So that, waiting for the open, it would be answered within the specification's time.</summary>
      public that_it_is_opening() => Settings["answerWithinSeconds"] = 5;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         var letTheOpensProceed = PrivateRider.HoldTheOpens();
         var warming = Call("warm_worktree", new JObject { ["solutionPath"] = TheRootSolution });
         try
         {
            await Until(() => PrivateRider.Opened.Length > 0, "the private Rider to begin opening the root solution");
            _answer = await CallNamingAFileOfTheServer(solution: TheServerSolution);
         }
         finally
         {
            letTheOpensProceed();
            await warming;
         }
      }

      [XF] public void it_is_refused_saying_the_worktree_is_opening_that_one_and_to_name_it_or_close_it_first() =>
         _answer.Must().Be(RefusedWhileTheCheckoutServes(TheRootSolution, TheServerSolution, opening: true));

      [XF] public void the_private_Rider_opens_no_other_solution() => PrivateRider.Opened.Must().SequenceEqual([TheRootSolution]);
   }
}
