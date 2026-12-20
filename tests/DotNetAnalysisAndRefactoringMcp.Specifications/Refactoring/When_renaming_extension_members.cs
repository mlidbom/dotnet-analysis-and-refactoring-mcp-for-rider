using Compze.Must;
using Compze.xUnitBDD;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

public class When_renaming_extension_members(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Folder = "Shapes/ExtensionRenames/";
   const string Caller = "Shapes.Drawing/PrintShop.cs";
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void the_preview_lists_the_caller_and_both_overloads_crefs() =>
      _the.Preview.Must().Contain("PrintShop.cs").Contain("PrintFrame.cs").Contain("Print.cs").NotContain("conflict");

   [XF] public void the_preview_changes_no_file() => _the.AfterPreview.Must().Be(_the.Before);

   [XF] public void a_duplicate_parameter_still_rejects_the_rename() =>
      _the.Conflict.Must().Contain("Didn't rename").Contain("error conflict");

   [XF] public void the_first_overload_retains_the_receiver() =>
      _the.Print.Must().Contain("PrintExtensions.Attach(Print)");

   [XF] public void the_other_overload_retains_the_original_type_spellings_and_spacing() =>
      _the.Print.Must().Contain("PrintExtensions.Attach(Print,PrintFrame)");

   [XF] public void another_file_retains_its_own_spacing() =>
      _the.Frame.Must().Contain("PrintExtensions.Attach(Print, PrintFrame)");

   [XF] public void named_arguments_follow_the_parameter_in_both_call_forms() =>
      _the.Calls.Must().Contain("print.Trim(border: 1) + PrintExtensions.Trim(print, length: 7, border: 2)");

   [XF] public void an_overload_with_an_identically_spelled_parameter_is_unchanged() =>
      _the.Calls.Must().Contain("print.Trim(margin: 3.5)");

   [XF] public void the_method_body_uses_the_renamed_parameters() =>
      _the.Declarations.Must().Contain("Trim(int border, int length = 10) => length - border");

   [XF] public void starting_at_a_named_argument_in_a_lambda_renames_the_parameter() =>
      _the.Declarations.Must().Contain("Shade(int intensity = 2) => intensity");

   [XF] public void the_argument_in_the_lambda_follows_the_rename() => _the.Calls.Must().Contain("it.Shade(intensity: 3)");

   [XF] public void the_overload_and_parameter_renames_have_no_warnings_or_conflicts() =>
      _the.Answers.Must().NotContain("WARNING").NotContain("conflict").NotContain("error");

   [XF] public void the_rename_warns_when_a_cref_becomes_ambiguous() =>
      _the.Ambiguity.Must().Contain("WARNING: Rider found new cref warnings").Contain("PrintExtensions.cs:3:").Contain("Ambiguous cref 'Display'");

   [XF] public void editing_the_adjacent_cref_preserves_the_signatureless_cref() =>
      _the.Gallery.Must().Contain("PrintExtensions.Display\"/> after <see cref=\"PrintExtensions.Attach(Print)");

   [XF] public void editing_the_adjacent_cref_does_not_repeat_the_existing_warning() =>
      _the.Answers.Must().NotContain("Ambiguous cref 'Display'");

   sealed record Observed(string Before, string Preview, string AfterPreview, string Conflict, string Print, string Frame,
                          string Declarations, string Calls, string Answers, string Ambiguity, string Gallery);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = sandbox.PathOf(Folder + "PrintExtensions.cs");
      var before = Code();
      var methods = new[] { At(8, "Mount", "Attach"), At(9, "Mount", "Attach") };
      var parameters = new[] { At(10, "margin", "border"), At(10, "height", "length", false) };
      var preview = Call(new { renames = methods.Concat(parameters).ToArray(), dryRun = true });
      var afterPreview = Code();
      var conflict = Call(At(10, "margin", "height"));
      var ambiguity = Call(At(12, "Hang", "Display"));
      var answers = Call(new { renames = methods }) + Call(new { renames = parameters })
                  + Call(At(7, "tone", "intensity", path: Caller));
      return new(before, preview, afterPreview, conflict, Read(Folder + "Print.cs"), Read(Folder + "PrintFrame.cs"),
                 File.ReadAllText(filePath), Read(Caller), answers, ambiguity, Read(Folder + "Gallery.cs"));

      string Code() => File.ReadAllText(filePath) + Read(Folder + "Print.cs") + Read(Folder + "PrintFrame.cs") + Read(Folder + "Gallery.cs") + Read(Caller);
      string Read(string path) => File.ReadAllText(sandbox.PathOf(path));
      string Call(object arguments) => sandbox.McpServer.CallTool("rename_symbol", arguments);
      object At(int line, string oldName, string newName, bool renameParameterInHierarchy = true, string? path = null)
      {
         var file = path == null ? filePath : sandbox.PathOf(path);
         var column = File.ReadAllLines(file)[line - 1].IndexOf(oldName, StringComparison.Ordinal) + 1;
         return new { filePath = file, line, column, newName, renameParameterInHierarchy };
      }
   }
}
