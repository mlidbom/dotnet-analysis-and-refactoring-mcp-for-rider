using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   Every reload takes six seconds. The first read gives up after four. The next can finish in time
///   only if it joins the first reload and the check remembers what Rider loaded.
/// </summary>
public class When_a_reload_outlasts_a_read(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Behind = "still loading the project model";
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_first_read_warns_that_references_can_be_stale() => _the.First.Must().Contain(Behind);
   [XF] public void the_next_read_joins_the_reload() => _the.Second.Must().NotContain(Behind);
   [XF] public void further_reads_request_no_more_reloads() => _the.Third.Must().NotContain(Behind);

   sealed record Observed(string First, string Second, string Third);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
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
         ["dev.magnus.royder/holdReloadSeconds"] = 6,
         ["dev.magnus.royder/missingTrackerMethod"] = true
      }).Text;
   }
}
