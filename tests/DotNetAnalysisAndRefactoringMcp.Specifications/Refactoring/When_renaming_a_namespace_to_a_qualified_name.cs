using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   <c>Shapes.Drawing.Gazetteers</c>, used from <c>Shapes.Drawing</c> by a <c>using</c> directive, renamed at its
///   declaration to the qualified name <c>Shapes.Atlases.Gazetteers</c>: moved into another namespace, as Rider's Rename
///   Namespace moves it.
/// </summary>
/// <remarks>
///   It changes files, so it renames once, for every fact: xUnit makes an instance per fact, and runs a class's facts
///   one at a time.
/// </remarks>
public class When_renaming_a_namespace_to_a_qualified_name(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<Observed> Once = new();

   readonly Observed _the = Once.Result(() => Observe(sandbox));

   [XF] public void its_declaration_takes_the_qualified_name() => _the.Gazetteer.Must().StartWith("namespace Shapes.Atlases.Gazetteers;");
   [XF] public void the_using_directive_is_renamed() => _the.Lookup.Must().StartWith("using Shapes.Atlases.Gazetteers;");
   [XF] public void and_leaves_no_errors() => _the.Errors.Must().Satisfy(it => it.All(answer => answer.ContainsOrdinal("0 diagnostics")));

   sealed record Observed(string Answer, string Gazetteer, string Lookup, List<string> Errors);

   static Observed Observe(TheSandboxWithTheFixtureSolution sandbox)
   {
      string[] files = [sandbox.PathOf("Shapes.Drawing/Gazetteers/Gazetteer.cs"), sandbox.PathOf("Shapes.Drawing/PlaceLookup.cs")];
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { filePath = files[0], line = 1, column = 26, newName = "Shapes.Atlases.Gazetteers" });
      return new Observed(answer,
                          File.ReadAllText(files[0]),
                          File.ReadAllText(files[1]),
                          [.. files.Select(it => sandbox.McpServer.CallTool("get_file_errors", new { filePath = it }))]);
   }
}
