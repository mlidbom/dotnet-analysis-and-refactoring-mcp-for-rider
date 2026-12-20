using System.Text.Json.Nodes;
using Compze.Must;
using Compze.SystemCE;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   The first rename changes 61 places in one file of a four-part class and two other files.
///   Committing the first file as a single replacement used to lose all 42 later targets inside it.
/// </summary>
public class When_a_batch_renames_a_field_used_across_partial_files(TheSandboxWithTheFixtureSolution sandbox)
{
   const string Field = "TheFirstAccount";
   const string Renamed = "FirstAccount";
   const int Later = 42;
   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void the_field_and_all_its_uses_in_the_main_file_are_renamed() =>
      _the.Main.Must().NotContain(Field).Contain($"static readonly int {Renamed} = 7;");

   [XF] public void the_other_two_parts_that_use_the_field_change_too() =>
      _the.Others.Must().NotContain(Field).Contain($"Weekly11 => {Renamed}").Contain($"Monthly => {Renamed}");

   [XF] public void no_later_target_is_lost() => _the.Answer.Must().NotContain("no longer available").NotContain("could not verify");

   [XF] public void all_42_later_declarations_are_renamed_including_any_sent_again_as_directed() =>
      _the.Main.Must().Satisfy(text => Enumerable.Range(0, Later).All(it => text.ContainsOrdinal($"Next{it} => {Renamed} + {it};")));

   sealed record Observed(string Answer, string Main, string Others);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var filePath = Part("");
      var weekly = Part(".Weekly");
      var monthly = Part(".Monthly");
      var members = Enumerable.Range(0, 60).Select(it => $"   static int Value{it} => {Field} + {it};");
      sandbox.McpServer.ChangeOnDiskAndWaitForTheFileWatcher(() =>
      {
         Write(filePath, $"   static readonly int {Field} = 7;\n" + string.Join("\n", members));
         Write(weekly, string.Join("\n", Enumerable.Range(0, 12).Select(it => $"   static int Weekly{it} => {Field};")));
         Write(monthly, $"   static int Monthly => {Field};");
         Write(Part(".Daily"), "   static int Daily => 1;");
      });

      var original = File.ReadAllLines(filePath);
      object[] renames = [new { symbolName = $"Shapes.Drawing.Renaming.PartialAccounts.{Field}", newName = Renamed },
                          .. Enumerable.Range(0, Later).Select(it => At($"Value{it} ", $"Next{it}"))];
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames });
      const string retry = "Send it again as ";
      var left = answer.Split('\n').Where(it => it.ContainsOrdinal(retry)).Select(it => JsonNode.Parse(it[(it.IndexOfOrdinal(retry) + retry.Length)..])).ToArray();
      if(left.Length > 0) answer += sandbox.McpServer.CallTool("rename_symbol", new { renames = left });
      return new Observed(answer, File.ReadAllText(filePath), File.ReadAllText(weekly) + File.ReadAllText(monthly));

      string Part(string suffix) => sandbox.PathOf($"Shapes.Drawing/Renaming/PartialAccounts{suffix}.cs");
      static void Write(string file, string body) => File.WriteAllText(file, $"namespace Shapes.Drawing.Renaming;\npublic abstract partial class PartialAccounts\n{{\n{body}\n}}\n");
      object At(string oldName, string newName)
      {
         var index = Array.FindIndex(original, it => it.ContainsOrdinal(oldName));
         return new { filePath, line = index + 1, column = original[index].IndexOfOrdinal(oldName) + 1, newName };
      }
   }
}
