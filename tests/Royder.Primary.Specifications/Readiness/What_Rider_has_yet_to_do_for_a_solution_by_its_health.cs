using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Worktrees;
using static Compze.Must.MustActions;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Readiness;

/// <summary>
///   What a worktree's warm-up waits for, by the private Rider's row of the solution in its health, before the primary
///   passes calls for it on to that Rider.
/// </summary>
public class What_Rider_has_yet_to_do_for_a_solution_by_its_health
{
   const string TheStagedHost = "the packaged host's hash";

   /// <summary>The private Rider's row of the solution, which each context changes: at first, of a solution it is ready for.</summary>
   protected JObject? Row { get; set; } = new()
   {
      ["path"] = @"C:\Dev\Worktree\Solution.sln", ["indexing"] = false,
      ["tools"] = new JObject { ["build"] = "primary-0123456789abcdef", ["host"] = TheStagedHost },
      ["sourceGeneratorsReady"] = true
   };

   protected string? YetToDo => RiderReadiness.WhatRiderHasYetToDo(Row, TheStagedHost);

   [XF] public void nothing_once_it_is_indexed_serves_tools_built_against_the_staged_host_and_has_run_the_source_generators() =>
      YetToDo.Must().BeNull();

   public class when_its_health_lists_no_row_for_the_solution : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_its_health_lists_no_row_for_the_solution() => Row = null;

      [XF] public void the_warm_up_waits_for_Rider_s_backend_to_register_the_solution() => YetToDo.Must().Be("Rider's backend to register the solution");
   }

   public class when_its_health_of_the_solution_failed : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_its_health_of_the_solution_failed() => Row!["healthFailed"] = "The solution's state could not be read.";

      [XF] public void the_warm_up_waits_for_Rider_to_report_the_solution_s_state() =>
         YetToDo.Must().Be("Rider to report the solution's state, which it failed to");
   }

   public class when_it_is_indexing : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_it_is_indexing() => Row!["indexing"] = true;

      [XF] public void the_warm_up_waits_for_Rider_to_finish_indexing_it() => YetToDo.Must().Be("Rider to finish indexing it");
   }

   public class when_it_does_not_say_whether_it_is_indexing : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_it_does_not_say_whether_it_is_indexing() => Row!.Remove("indexing");

      [XF] public void the_warm_up_waits_for_Rider_to_finish_indexing_it() => YetToDo.Must().Be("Rider to finish indexing it");
   }

   public class when_it_serves_no_tools_build : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_it_serves_no_tools_build() => Row!.Remove("tools");

      [XF] public void the_warm_up_waits_for_Rider_to_serve_the_staged_tools() => YetToDo.Must().Be("Rider to serve the staged tools");
   }

   public class when_it_serves_tools_built_against_another_host : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_it_serves_tools_built_against_another_host() => Row!["tools"]!["host"] = "another host's hash";

      [XF] public void the_warm_up_waits_for_Rider_to_serve_the_staged_tools() => YetToDo.Must().Be("Rider to serve the staged tools");
   }

   public class when_its_source_generators_have_yet_to_run : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_its_source_generators_have_yet_to_run() => Row!["sourceGeneratorsReady"] = false;

      [XF] public void the_warm_up_waits_for_Rider_to_load_its_projects_and_run_their_source_generators() =>
         YetToDo.Must().Be("Rider to load its projects and run their source generators");
   }

   public class when_it_has_no_source_generators_to_run : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_it_has_no_source_generators_to_run() => Row!["sourceGeneratorsReady"] = JValue.CreateNull();

      [XF] public void nothing() => YetToDo.Must().BeNull();
   }

   public class when_it_says_nothing_of_its_source_generators : What_Rider_has_yet_to_do_for_a_solution_by_its_health
   {
      public when_it_says_nothing_of_its_source_generators() => Row!.Remove("sourceGeneratorsReady");

      [XF] public void the_warm_up_fails_as_on_a_Rider_build_that_does_not_report_their_readiness() =>
         Invoking(() => YetToDo).Must().Throw<InvalidOperationException>().Which.Message.Must().Contain("does not report source generator readiness");
   }
}
