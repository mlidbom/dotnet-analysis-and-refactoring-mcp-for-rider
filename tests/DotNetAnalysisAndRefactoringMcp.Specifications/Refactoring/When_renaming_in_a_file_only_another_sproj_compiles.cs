using Compze.Must;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   Shapes.csproj holds <c>Examples/LeafletExample.cs</c> as a None item, and Shapes.Web.csproj compiles it through a
///   link, as Compze's sprojs hold their documentation examples and its website compiles them.
/// </summary>
public class When_renaming_in_a_file_only_another_sproj_compiles(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Example = "Shapes/Examples/LeafletExample.cs";
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void finding_usages_at_a_position_finds_the_call() => _the.Usages.Must().Contain("Folds() + 1");

   [XF] public void a_rename_at_a_position_renames_the_declaration_and_its_call() =>
      _the.Code.Must().Contain("static int Sheets() => 3").Contain("Sheets() + 1");

   [XF] public void a_batch_rename_by_name_renames_the_declaration() => _the.Code.Must().Contain("static int Sections() =>");

   [XF] public void the_renames_answer_without_warnings_or_errors() =>
      _the.Answers.Must().Contain("Renamed").NotContain("WARNING").NotContain("error").NotContain("cannot be renamed");

   sealed record Observed(string Usages, string Answers, string Code);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf(Example);
      var usages = sandbox.McpServer.CallTool("find_usages", At(6, "Folds"));
      var answers = sandbox.McpServer.CallTool("rename_symbol", new { filePath, line = 6, column = Column(6, "Folds"), newName = "Sheets" })
                  + sandbox.McpServer.CallTool("rename_symbol", new { renames = new[] { new { symbolName = "LeafletExample.Panels", newName = "Sections" } } });
      return new(usages, answers, File.ReadAllText(filePath));

      object At(int line, string name) => new { filePath, line, column = Column(line, name) };
      int Column(int line, string name) => File.ReadAllLines(filePath)[line - 1].IndexOf(name, StringComparison.Ordinal) + 1;
   }
}
