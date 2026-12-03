using Compze.Must;
using Compze.xUnitBDD;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.AtRealSize;

/// <summary>
///   <c>IComponentRegistrar</c>, of the fixture's Compze, used in 249 files of 61 sprojs, renamed for real to
///   <c>IComponentRegistry</c>, as an agent renames a type in a real solution. On 2026-12-02 a check of the crefs a
///   rename leaves behind read every file's text, which made each rename in a solution of 4,000 files take 116 s instead
///   of 2 s, and no specification noticed: the fixture had 56 files.
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: a rename that failed fails every fact at once, rather than
///   each waiting for its own.
/// </remarks>
public class When_renaming_a_type_used_in_249_files(TheSandboxWithTheFixtureSolution sandbox)
{
   /// <summary>
   ///   Two and a half times the 6.5 to 8 s it took in the sandbox on 2026-12-03, most of it saving the files. With
   ///   7485887's check put back, it took 8 and 15 s, under this limit: in the sandbox, Rider read each file in about a
   ///   millisecond. <see cref="When_renaming_a_type_used_in_4_files"/> and
   ///   <see cref="When_renaming_a_namespace_used_in_hundreds_of_files_and_a_type_straight_after"/> fail with it.
   /// </summary>
   const double SecondsItMayTake = 20;

   static Lazy<Observed>? _observed;

   readonly Observed _the = (_observed ??= new Lazy<Observed>(() => Observe(sandbox))).Value;

   [XF] public void the_answer_says_it_renamed_it() => _the.Answer.Must().StartWith("Renamed interface Compze.DependencyInjection.Abstractions.IComponentRegistrar to IComponentRegistry.");

   [XF] public void the_call_takes_less_than_its_time_limit() => _the.Record.Must().Satisfy(it => it.TotalMs < SecondsItMayTake * 1000);

   [XF] public void the_declaration_is_renamed() => _the.Declaration.Must().Contain("public interface IComponentRegistry");

   sealed record Observed(string Answer, ToolCallRecord Record, string Declaration);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = "";
      var record = sandbox.RecordsOfTheCallsMadeBy(() => answer = sandbox.McpServer.CallTool("rename_symbol", new
                                                                                                            {
                                                                                                               symbolName = "Compze.DependencyInjection.Abstractions.IComponentRegistrar",
                                                                                                               newName = "IComponentRegistry"
                                                                                                            }))
                          .Single();
      return new Observed(answer, record, File.ReadAllText(sandbox.PathOf("Compze/src/Compze.DependencyInjection/Abstractions/_Compze.Utilities.DependencyInjection.Abstractions.cs")));
   }
}
