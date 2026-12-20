using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>Two lambdas in one expression can each have a parameter with the same sname.</summary>
public class When_renaming_a_lambda_parameter(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void a_sibling_in_the_same_chain_is_no_conflict() => _the.Chain.Must().StartWith("Renamed ").NotContain("error conflict");
   [XF] public void a_sibling_in_the_same_call_is_no_conflict() => _the.Call.Must().StartWith("Renamed ").NotContain("error conflict");
   [XF] public void both_parameters_and_their_uses_change() =>
      _the.Code.Must().Contain("Where(it => it > 0).Select(it => it * 2)").Contain("ToDictionary(it => it, it => it * 2)");

   [XF] public void two_parameters_in_one_lambda_still_conflict() => _the.SameLambda.Must().StartWith("Didn't rename").Contain("error conflict");
   [XF] public void neither_parameter_of_that_lambda_changes() => _the.Code.Must().Contain("Select((it, index) => it * index)");

   [XF] public void the_sibling_can_follow_the_renamed_parameter_at_a_shifted_position() =>
      _the.Code.Must().Contain("ToDictionary(position => position + 1, position => position * 2)");

   sealed record Observed(string Chain, string Call, string SameLambda, string Code);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf("Shapes.Drawing/Renaming/PixelLambdas.cs");
      var lines = File.ReadAllLines(filePath);
      At("p =>", "position");
      return new Observed(At("pixel =>"), At("value =>"), At("index)"), File.ReadAllText(filePath));

      string At(string parameter, string newName = "it")
      {
         var index = Array.FindIndex(lines, it => it.ContainsOrdinal(parameter));
         var column = lines[index].IndexOfOrdinal(parameter) + 1;
         return sandbox.McpServer.CallTool("rename_symbol", new { filePath, line = index + 1, column, newName });
      }
   }
}
