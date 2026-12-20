using Compze.Must;
using Compze.xUnitBDD;
using Newtonsoft.Json.Linq;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.UnfinishedEdits;

/// <summary>A late batch whose first rename alone lists more files than fit in a late outcome.</summary>
public class When_a_rename_batch_answers_late : When_an_edit_is_still_being_applied_in_the_private_Rider_at_the_deadline
{
   static readonly string BatchAnswer =
      "=== [1/3] Disk ===\nRenamed Circle to Disk.\n" + string.Join('\n', Enumerable.Range(1, 200).Select(it => $"Drawing{it}.cs")) +
      "\n\n=== [2/3] Square ===\nRefused because of a conflict." +
      "\n\n=== [3/3] Edge ===\nNot attempted: the batch stopped to answer in time. Send it again as " +
      """{"filePath":"Program.cs","line":2,"column":17,"newName":"Edge"}""" +
      "\n\nThe batch stopped after 57 seconds of its 40 second budget.";

   string _outcome = null!;

   protected override JObject TheEdit => new()
   {
      ["solutionName"] = GitRepositories.SolutionOf(Repositories.Named),
      ["renames"] = new JArray(new JObject { ["symbolName"] = "Circle", ["newName"] = "Disk" },
                               new JObject { ["symbolName"] = "Rectangle", ["newName"] = "Square" },
                               new JObject { ["symbolName"] = "Side", ["newName"] = "Edge" })
   };

   public override async ValueTask InitializeAsync()
   {
      await base.InitializeAsync();
      PrivateRider.AnswersTheHeldCall("rename_symbol", BatchAnswer, isError: false);
      var file = new JObject { ["filePath"] = GitRepositories.FileIn(Repositories.Named) };
      _outcome = (await TheFirstAnswerWithABlockAdded(() => TextsOfTheAnswerTo("find_usages", file)))[1];
   }

   [XF] public void the_next_answer_points_to_the_whole_batch_including_the_refusal_retry_arguments_and_timing() =>
      File.ReadAllText(_outcome.Split('\n').Last()).Must().Be(BatchAnswer);

   public class and_the_folder_for_the_answers_cannot_be_created : When_a_rename_batch_answers_late
   {
      public and_the_folder_for_the_answers_cannot_be_created() =>
         File.WriteAllText(Path.Combine(Path.GetDirectoryName(Settings["catalogFile"]!.GetValue<string>())!, "late-renames"), "occupied");

      [XF] public void the_answer_includes_the_whole_batch_instead() => _outcome.Must().EndWith(BatchAnswer);
   }
}
