using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   The first read gives up after four seconds. The shared check ends at six seconds, either with
///   a completed reload or by its own deadline. Another reload would make the next read warn too.
/// </summary>
public class When_a_reload_outlasts_a_read(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Behind = "still loading the project model";
   static readonly RunOnce<Observed> Once = new();
   static readonly RunOnce<Observed> Timeout = new();
   readonly TheSandboxWithTheFixtureSolution _sandbox = sandbox;
   Observed Completed => Once.Result(() => Observe(_sandbox, hold: 6));
   Observed TimedOut => Timeout.Result(() => Observe(_sandbox, hold: 60, limit: 6));

   [XF] public void the_first_read_warns_that_references_can_be_stale() => Completed.First.Must().Contain(Behind);
   [XF] public void the_next_read_joins_the_reload() => Completed.Second.Must().NotContain(Behind);
   [XF] public void further_reads_request_no_more_reloads() => Completed.Third.Must().NotContain(Behind);
   [XF] public void a_stalled_reload_also_outlasts_the_first_read() => TimedOut.First.Must().Contain(Behind);
   [XF] public void the_check_releases_the_next_read_at_its_own_deadline() => TimedOut.Second.Must().NotContain(Behind);
   [XF] public void a_later_read_does_not_restart_the_stalled_reload() => TimedOut.Third.Must().NotContain(Behind);

   sealed record Observed(string First, string Second, string Third);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox, int hold, int? limit = null)
   {
      var packages = sandbox.PathOf("Directory.Packages.props");
      var original = File.ReadAllText(packages);
      var server = sandbox.McpServer;
      server.CallTool("get_solution_structure", new {});
      try
      {
         File.WriteAllText(packages, "<Project><PropertyGroup><PaletteVersion>2</PaletteVersion></PropertyGroup></Project>");
         return new Observed(Read(), Read(), Read());
      }
      finally
      {
         File.WriteAllText(packages, original);
         server.CallTool("get_solution_structure", new {});
      }

      string Read() => server.CallWithMeta("get_solution_structure", new {}, new JsonObject
      {
         ["dev.magnus.royder/holdReloadSeconds"] = hold,
         ["dev.magnus.royder/projectModelTimeoutSeconds"] = limit,
         ["dev.magnus.royder/missingTrackerMethod"] = true
      }).Text;
   }
}
