using System.Text;
using System.Text.Json.Nodes;
using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.FailuresAfterAnEdit;

/// <summary>A mapping prevents truncation and its handle also prevents replacement until after the answer.</summary>
public class When_a_renames_file_stays_locked(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<RenameWithAMappedFile> Once = new();
   readonly RenameWithAMappedFile _the = Once.Result(() => new RenameWithAMappedFile(sandbox, "Held", keepMapped: true));

   [XF] public void the_result_warns_of_the_failed_write() =>
      _the.Answer.Must().Contain("Changed 2 files").Contain("WARNING: Rider applied this edit, but writing failed").NotContain("hadn't saved");

   [XF] public void it_says_which_file_holds_the_edit_and_which_doesnt() =>
      _the.Answer.Must().Contain(@"Holds the edit: Shapes.Drawing\FailuresAfterAnEdit\HeldDerived.cs")
          .Contain(@"Missing the edit: Shapes.Drawing\FailuresAfterAnEdit\HeldBase.cs");

   [XF] public void the_base_file_is_whole_and_unchanged() =>
      _the.Bytes.Must().SequenceEqual(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(_the.Original)));

   [XF] public void the_override_holds_the_rename() => _the.Override.Must().Contain("override int Elevation()");

   [XF] public void rider_has_the_old_declaration_again() =>
      _the.Source.Must().Contain("abstract int Height()").NotContain("differs from disk");

   [XF] public void the_batch_stops() => _the.Answer.Must().Contain("Not attempted: check the files");

   [XF] public void sending_the_suggested_item_again_completes_the_rename()
   {
      var line = _the.Answer.Split('\n').Single(it => it.ContainsOrdinal("send it again as "));
      var retry = JsonNode.Parse(line[line.IndexOf('{', StringComparison.Ordinal)..])!;
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames = new[] { retry } });
      answer.Must().Contain("Renamed ").NotContain("WARNING");
      File.ReadAllText(_the.FilePath).Must().Be(_the.Renamed);
   }
}
