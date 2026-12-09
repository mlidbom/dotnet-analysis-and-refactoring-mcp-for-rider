using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   <c>Shapes.Drawing.Almanacs</c>, with <c>Shapes.Drawing.Almanacs.Seasons</c> nested in it and used from
///   <c>Shapes.Drawing</c> by <c>using</c> directives and a qualified name, renamed at its declaration to <c>Calendars</c>.
///   Until 2026-12-02 the tool refused every namespace: "cannot be renamed: UnsupportedLanguage".
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: xUnit makes an instance per fact, and runs a class's facts
///   one at a time.
/// </remarks>
public class When_renaming_a_namespace(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void the_answer_says_it_renamed_it() => _the.Answer.Must().StartWith("Renamed namespace Shapes.Drawing.Almanacs to Calendars.");
   [XF] public void its_declaration_is_renamed() => _the.Almanac.Must().StartWith("namespace Shapes.Drawing.Calendars;");
   [XF] public void and_the_declaration_of_the_namespace_nested_in_it() => _the.Season.Must().StartWith("namespace Shapes.Drawing.Calendars.Seasons;");
   [XF] public void the_using_directive_of_the_namespace_is_renamed() => _the.Reading.Must().StartWith("using Shapes.Drawing.Calendars;");
   [XF] public void and_that_of_the_namespace_nested_in_it() => _the.Reading.Must().Contain("using Shapes.Drawing.Calendars.Seasons;");
   [XF] public void and_the_qualified_name() => _the.Reading.Must().Contain("public static Shapes.Drawing.Calendars.Almanac Qualified()");
   [XF] public void and_leaves_no_errors() => _the.Errors.Must().Satisfy(it => it.All(answer => answer.ContainsOrdinal("0 diagnostics")));

   sealed record Observed(string Answer, string Almanac, string Season, string Reading, List<string> Errors);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { filePath = sandbox.PathOf("Shapes.Drawing/Almanacs/Almanac.cs"), line = 1, column = 26, newName = "Calendars" });
      string[] files = [sandbox.PathOf("Shapes.Drawing/Almanacs/Almanac.cs"), sandbox.PathOf("Shapes.Drawing/Almanacs/Seasons/Season.cs"), sandbox.PathOf("Shapes.Drawing/AlmanacReading.cs")];
      return new Observed(answer,
                          File.ReadAllText(files[0]),
                          File.ReadAllText(files[1]),
                          File.ReadAllText(files[2]),
                          [.. files.Select(it => sandbox.McpServer.CallTool("get_file_errors", new { filePath = it }))]);
   }
}
