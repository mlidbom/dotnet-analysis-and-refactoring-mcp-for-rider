using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.SolutionChoice;

/// <summary>
///   A call naming no solution goes to the solution the private Rider has open or is opening for the checkout, when it
///   lists the projects of the files the call names, though another solution fits them better by where it lies.
/// </summary>
/// <remarks>
///   On 2026-12-09 a call for a file of a cfproj of <c>~/.claude</c>, while its worktree's <c>ClaudeTooling.slnx</c> was
///   opening, had the cfproj's own solution opened instead, and the calls naming <c>ClaudeTooling.slnx</c> were refused.
/// </remarks>
public class When_a_call_names_a_file_and_no_solution_in_a_checkout_the_private_Rider_serves : ACheckoutWithTwoSolutions
{
   ToolAnswer _answer = null!;

   public class that_has_its_root_solution_open : When_a_call_names_a_file_and_no_solution_in_a_checkout_the_private_Rider_serves
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         await Call("warm_worktree", new JObject { ["solutionPath"] = TheRootSolution });
         _answer = await CallNamingAFileOfTheServer();
      }

      [XF] public void it_is_answered_by_the_private_Rider_for_the_root_solution() => _answer.Must().Be(AnsweredByThePrivateRiderFor(TheRootSolution));

      [XF] public void the_private_Rider_opens_no_other_solution() => PrivateRider.Opened.Must().SequenceEqual([TheRootSolution]);
   }

   public abstract class that_is_opening_its_root_solution : When_a_call_names_a_file_and_no_solution_in_a_checkout_the_private_Rider_serves
   {
      /// <summary>So that the call, waiting for the open, is answered by its deadline within the specification's time.</summary>
      protected that_is_opening_its_root_solution() => Settings["answerWithinSeconds"] = 2;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         var letTheOpensProceed = PrivateRider.HoldTheOpens();
         var warming = Call("warm_worktree", new JObject { ["solutionPath"] = TheRootSolution });
         try
         {
            await Until(() => PrivateRider.Opened.Length > 0, "the private Rider to begin opening the root solution");
            _answer = await CallNamingAFileOfTheServer();
         }
         finally
         {
            letTheOpensProceed();
            await warming;
         }
      }

      public class and_it_lists_the_project_of_the_file_too : that_is_opening_its_root_solution
      {
         [XF] public void the_call_waits_for_the_root_solution_and_is_told_by_its_deadline_that_it_is_still_opening() =>
            _answer.Must().Satisfy(it => it.OnlyTheWarmUpContinues && it.Text.StartsWithOrdinal($"'{TheRootSolution}' is still opening"));

         [XF] public void the_private_Rider_opens_no_other_solution() => PrivateRider.Opened.Must().SequenceEqual([TheRootSolution]);
      }

      public class and_only_the_server_s_solution_lists_the_project_of_the_file : that_is_opening_its_root_solution
      {
         protected override bool TheRootSolutionListsTheServer => false;

         [XF] public void the_call_is_refused_saying_the_worktree_is_opening_the_root_solution_and_to_name_it_or_close_it_first() =>
            _answer.Must().Be(RefusedWhileTheCheckoutServes(TheRootSolution, TheServerSolution, opening: true));

         [XF] public void the_private_Rider_opens_no_other_solution() => PrivateRider.Opened.Must().SequenceEqual([TheRootSolution]);
      }
   }
}
