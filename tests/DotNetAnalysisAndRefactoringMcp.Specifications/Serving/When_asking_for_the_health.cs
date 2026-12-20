using System.Text.Json;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Serving;

/// <summary><c>GET /health</c>, the readiness check that session hooks and the development tools wait on.</summary>
public class When_asking_for_the_health(TheSandboxWithTheFixtureSolution sandbox)
{
   readonly JsonElement _health = sandbox.McpServer.Health();

   JsonElement TheFixtureSolution => _health.GetProperty("solutions").EnumerateArray().Single();

   [XF] public void it_lists_the_fixture_solution_with_its_path() => TheFixtureSolution.GetProperty("path").GetString().Must().Contain(TheSandboxWithTheFixtureSolution.SolutionFile);

   [XF] public void it_names_the_fixture_solution() =>
      TheFixtureSolution.GetProperty("name").GetString().Must().Be(TheSandboxWithTheFixtureSolution.SolutionName);

   [XF] public void it_reports_source_generator_readiness_for_the_fixture_with_sdk_analyzers() =>
      TheFixtureSolution.GetProperty("sourceGeneratorsReady").ValueKind.Must().Satisfy(it => it is JsonValueKind.True or JsonValueKind.False);

   [XF] public void indexing_agrees_with_the_only_solution_in_the_same_answer() =>
      _health.GetProperty("indexing").GetBoolean().Must().Be(TheFixtureSolution.GetProperty("indexing").GetBoolean());

   /// <summary>A preceding specification's edit can still be indexing when the first response arrives.</summary>
   [XF] public void it_reports_ready_once_indexing_finishes() => IndexingAfterEditsSettle().Must().Be(false);

   bool IndexingAfterEditsSettle()
   {
      var health = _health;
      var deadline = DateTime.UtcNow.AddSeconds(10);
      while(health.GetProperty("indexing").GetBoolean() && DateTime.UtcNow < deadline)
      {
         Thread.Sleep(100);
         health = sandbox.McpServer.Health();
      }

      return health.GetProperty("indexing").GetBoolean();
   }

   [XF] public void it_says_which_tools_build_serves_the_fixture_solution() =>
      TheFixtureSolution.GetProperty("tools").GetProperty("build").GetString().Must().Satisfy(it => !string.IsNullOrEmpty(it));
}
