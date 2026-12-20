using Compze.Must;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_a_batch_renames_overloads_that_crefs_name_with_a_parameter_list(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Folder = "Shapes/OverloadRenames/";
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void the_preview_changes_no_file() => _the.AfterPreview.Must().Be(_the.Before);

   [XF] public void the_first_overloads_cref_keeps_its_parameter_list() =>
      _the.Interface.Must().Contain("<see cref=\"IKiln.Fire(int)\"/>");

   [XF] public void the_second_overloads_cref_keeps_its_authors_spacing() =>
      _the.Interface.Must().Contain("<see cref=\"IKiln.Fire(int, Glaze)\"/>");

   [XF] public void another_file_keeps_both_crefs_as_its_author_spelled_them() =>
      _the.Studio.Must().Contain("<see cref=\"IKiln.Fire(int)\"/>, then <see cref=\"IKiln.Fire(int,Glaze)\"/>");

   [XF] public void an_implementations_unqualified_cref_keeps_its_parameter_list() =>
      _the.Implementation.Must().Contain("<see cref=\"Fire(int)\"/>");

   [XF] public void no_cref_keeps_the_old_sname() => (_the.Interface + _the.Implementation + _the.Studio).Must().NotContain("FireAt");

   [XF] public void the_batch_answers_with_no_warning() => _the.Batch.Must().NotContain("WARNING").NotContain("Ambiguous");

   [XF] public void a_cref_without_a_parameter_list_gets_one_where_the_new_sname_is_overloaded() =>
      _the.Studio.Must().Contain("<see cref=\"Kiln.Cool()\"/>");

   [XF] public void renaming_into_an_overloaded_sname_answers_with_no_warning() =>
      _the.IntoAnOverload.Must().NotContain("WARNING").NotContain("Ambiguous");

   sealed record Observed(string Before, string AfterPreview, string Batch, string IntoAnOverload, string Interface,
                          string Implementation, string Studio);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var before = Code();
      var overloads = new[] { At("IKiln.cs", 6, "FireAt", "Fire"), At("IKiln.cs", 7, "FireAt", "Fire") };
      Call(new { renames = overloads, dryRun = true });
      var afterPreview = Code();
      var batch = Call(new { renames = overloads });
      var intoAnOverload = Call(At("Kiln.cs", 8, "Vent", "Cool"));
      return new(before, afterPreview, batch, intoAnOverload, Read("IKiln.cs"), Read("Kiln.cs"), Read("Studio.cs"));

      string Code() => Read("IKiln.cs") + Read("Kiln.cs") + Read("Studio.cs");
      string Read(string file) => File.ReadAllText(sandbox.PathOf(Folder + file));
      string Call(object arguments) => sandbox.McpServer.CallTool("rename_symbol", arguments);
      object At(string file, int line, string oldName, string newName)
      {
         var path = sandbox.PathOf(Folder + file);
         var column = File.ReadAllLines(path)[line - 1].IndexOf(oldName, StringComparison.Ordinal) + 1;
         return new { filePath = path, line, column, newName };
      }
   }
}
