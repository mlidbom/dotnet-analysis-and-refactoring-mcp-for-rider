using Compze.SystemBX;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Inspections;

/// <summary>Wait for solution-wide results in the sandbox, both on opening the fixture and after reloads.</summary>
static class SolutionWideInspection
{
   public static string Of(TheSandboxWithTheFixtureSolution sandbox, object scope)
   {
      var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(4);
      while(true)
      {
         var answer = sandbox.McpServer.CallTool("inspect_code", scope);
         if(answer.ContainsOrdinal("With solution-wide analysis")) return answer;
         if(DateTime.UtcNow > deadline) throw new TimeoutException("No solution-wide inspection. Last answer:\n" + answer);
         Thread.Sleep(1000);
      }
   }
}
