using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.WarmUp;

/// <summary>
///   The first call for a worktree no Rider has open: the private Rider opens its solution, and the warm-up waits until
///   the private Rider's health says it can answer for it. A call is answered by the deadline, a second here, with what
///   the warm-up waits for, and only the warm-up goes on.
/// </summary>
public class A_call_for_a_worktree_the_private_Rider_opens : APrimaryWithStandInRiders
{
   ToolAnswer _answer = null!;

   public A_call_for_a_worktree_the_private_Rider_opens() => Settings["answerWithinSeconds"] = 1;

   string TheSolution => GitRepositories.SolutionOf(Repositories.Named);

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      _answer = await CallNamingAFileIn(Repositories.Named);
   }

   /// <summary>Whether an answer says the solution is still opening and the warm-up waits for <paramref name="what"/>.</summary>
   static Func<ToolAnswer, bool> StillOpeningAndWaitingFor(string what) =>
      it => it.IsError && it.Text.Contains("is still opening") && it.Text.Contains($" waits for {what}. Only the warm-up continues");

   [XF] public void is_answered_by_the_private_Rider_once_its_health_says_the_solution_is_indexed_served_by_the_staged_tools_and_generated() =>
      _answer.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {TheSolution}", IsError: false));

   public class while_Rider_opens_the_solution : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_Rider_opens_the_solution() => PrivateRider.HoldsTheOpens();

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_to_open_the_solution() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider to open the solution"));
   }

   public class while_Rider_s_health_lists_no_row_of_the_solution : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_Rider_s_health_lists_no_row_of_the_solution() => PrivateRider.AsItReportsTheRow = _ => null;

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_s_backend_to_register_the_solution() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider's backend to register the solution"));
   }

   public class while_Rider_s_health_of_the_solution_fails : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_Rider_s_health_of_the_solution_fails() => PrivateRider.AsItReportsTheRow = row =>
      {
         row["healthFailed"] = "The solution's state could not be read.";
         return row;
      };

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_to_report_the_solution_s_state() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider to report the solution's state, which it failed to"));
   }

   public class while_Rider_indexes_the_solution : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_Rider_indexes_the_solution() => PrivateRider.AsItReportsTheRow = row =>
      {
         row["indexing"] = true;
         return row;
      };

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_to_finish_indexing_it() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider to finish indexing it"));
   }

   public class while_Rider_does_not_say_whether_it_indexes_the_solution : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_Rider_does_not_say_whether_it_indexes_the_solution() => PrivateRider.AsItReportsTheRow = row =>
      {
         row.Remove("indexing");
         return row;
      };

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_to_finish_indexing_it() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider to finish indexing it"));
   }

   public class while_Rider_serves_no_tools_for_the_solution : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_Rider_serves_no_tools_for_the_solution() => PrivateRider.AsItReportsTheRow = row =>
      {
         row.Remove("tools");
         return row;
      };

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_to_serve_the_staged_tools() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider to serve the staged tools"));
   }

   public class while_Rider_serves_tools_built_against_another_host : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_Rider_serves_tools_built_against_another_host() => PrivateRider.AsItReportsTheRow = row =>
      {
         row["tools"]!["host"] = "another host's hash";
         return row;
      };

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_to_serve_the_staged_tools() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider to serve the staged tools"));
   }

   public class while_the_solution_s_source_generators_have_yet_to_run : A_call_for_a_worktree_the_private_Rider_opens
   {
      public while_the_solution_s_source_generators_have_yet_to_run() => PrivateRider.AsItReportsTheRow = row =>
      {
         row["sourceGeneratorsReady"] = false;
         return row;
      };

      [XF] public void is_answered_that_the_warm_up_waits_for_Rider_to_load_its_projects_and_run_their_source_generators() =>
         _answer.Must().Satisfy(StillOpeningAndWaitingFor("Rider to load its projects and run their source generators"));
   }

   public class when_the_solution_has_no_source_generators_to_run : A_call_for_a_worktree_the_private_Rider_opens
   {
      public when_the_solution_has_no_source_generators_to_run() => PrivateRider.AsItReportsTheRow = row =>
      {
         row["sourceGeneratorsReady"] = null;
         return row;
      };

      [XF] public void is_answered_by_the_private_Rider() => _answer.Must().Be(new ToolAnswer($"The private Rider answered find_usages for {TheSolution}", IsError: false));
   }

   public class when_Rider_s_health_says_nothing_of_source_generators : A_call_for_a_worktree_the_private_Rider_opens
   {
      public when_Rider_s_health_says_nothing_of_source_generators() => PrivateRider.AsItReportsTheRow = row =>
      {
         row.Remove("sourceGeneratorsReady");
         return row;
      };

      [XF] public void is_answered_that_this_Rider_build_does_not_report_their_readiness() =>
         _answer.Must().Be(new ToolAnswer("This managed Rider build does not report source generator readiness.", IsError: true));

      [XF] public void the_private_Rider_closes_the_solution_it_failed_to_warm_up() =>
         PrivateRider.Closed.Must().SequenceEqual([new(TheSolution, Discarded: false)]);
   }

   public class when_Rider_fails_to_open_the_solution : A_call_for_a_worktree_the_private_Rider_opens
   {
      public when_Rider_fails_to_open_the_solution() => PrivateRider.FailsToOpenBecause = "Rider refused the solution.";

      [XF] public void is_answered_with_why() => _answer.Must().Be(new ToolAnswer("Rider refused the solution.", IsError: true));

      [XF] public void the_private_Rider_closes_the_solution_it_failed_to_open() =>
         PrivateRider.Closed.Must().SequenceEqual([new(TheSolution, Discarded: false)]);
   }
}
