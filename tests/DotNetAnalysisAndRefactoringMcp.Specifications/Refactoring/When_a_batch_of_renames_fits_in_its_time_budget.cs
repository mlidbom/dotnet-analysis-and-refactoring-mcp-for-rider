using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A batch of 20 renames of a method's parameters, more than the 16 a batch was limited to until 2026-12-03, which take
///   a few seconds of the sandbox's <see cref="TheSandboxWithTheFixtureSolution.BatchSeconds"/>.
/// </summary>
public class When_a_batch_of_renames_fits_in_its_time_budget(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Type = "TwentyParameters";

   static readonly RunOnce<(string Answer, AMethodOfManyParameters Method)> Once = new();
   readonly (string Answer, AMethodOfManyParameters Method) _the = Once.Result(() => Rename(sandbox));

   [XF] public void every_parameter_is_renamed() =>
      File.ReadAllText(_the.Method.File).Must().Be(_the.Method.Source(Type, renamed: 20));

   [XF] public void the_answer_says_each_rename_was_made() =>
      _the.Answer.Split('\n').Count(it => it.StartsWithOrdinal("Renamed parameter ")).Must().Be(20);

   [XF] public void no_rename_is_left_not_attempted() =>
      _the.Answer.Must().Satisfy(it => !it.ContainsOrdinal("Not attempted") && !it.ContainsOrdinal("The batch stopped"));

   static (string, AMethodOfManyParameters) Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var method = new AMethodOfManyParameters(sandbox, Type, count: 20);
      return (sandbox.McpServer.CallTool("rename_symbol", new { renames = method.Renames() }), method);
   }
}
