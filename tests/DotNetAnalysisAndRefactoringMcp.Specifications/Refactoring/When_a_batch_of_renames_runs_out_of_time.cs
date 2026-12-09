using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A batch of the most renames a batch takes, 100: a class, then each of its method's 95 parameters, then the method by
///   its old qualified name, a named tuple element of the class by its position, the property of a positional record in
///   the class by its old qualified name, and a compiled type by its name. They take more than the sandbox's
///   <see cref="TheSandboxWithTheFixtureSolution.BatchSeconds"/>: a parameter's rename took 0.18 to 0.24 seconds on
///   2026-12-03, and the disk sync before each waits 0.1 seconds alone.
/// </summary>
/// <remarks>
///   The last four are one of each way a batch finds its target again after the renames before it: by its declaration's
///   name, by the caret the caller gave, by the parameter that declares it, and by ReSharper's pointer to it.
/// </remarks>
public class When_a_batch_of_renames_runs_out_of_time(TheSandboxWithTheFixtureSolution sandbox)
{
   const string OldType = "ManyParameters";
   const string NewType = "ManyCoordinates";
   const string NotAttempted = "Not attempted: the batch stopped to answer in time.";
   const string ATupleElement = "public static (int First, int Second) Pair() => (0, 0);";
   const string APositionalRecord = "public sealed record Corner(int Across);";

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void the_class_is_renamed_with_its_file() =>
      new { FirstSection = _the.Sections[0], OldFileExists = File.Exists(_the.Method.FileOf(OldType)) }.Must()
         .Satisfy(it => it.FirstSection.StartsWithOrdinal("Renamed ") && it.FirstSection.ContainsOrdinal($"{_the.Method.Namespace}.{OldType} to {NewType}") && !it.OldFileExists);

   [XF] public void the_renames_it_started_come_first_and_every_one_after_them_was_not_attempted() =>
      _the.Sections.Must().Satisfy(it => it.SkipWhile(section => section.StartsWithOrdinal("Renamed ")).All(section => section.StartsWithOrdinal(NotAttempted)));

   [XF] public void it_starts_renames_of_parameters_and_stops_before_the_last_parameter() =>
      _the.Started.Must().BeGreaterThan(1).BeLessThan(_the.Method.OldNames.Length + 1);

   [XF] public void the_file_holds_the_new_names_of_the_parameters_renamed_and_the_old_names_of_the_rest() =>
      _the.Text.Must().Be(_the.Method.Source(NewType, _the.ParametersRenamed));

   [XF] public void each_parameter_not_attempted_is_sent_again_at_its_position_in_the_renamed_file_now()
   {
      var expected = _the.Method.OldNames.Zip(_the.Method.NewNames).Skip(_the.ParametersRenamed)
                         .Select(it => new SentAgainAtAPosition(_the.Method.FileOf(NewType), AMethodOfManyParameters.Line, AMethodOfManyParameters.ColumnOf(_the.ParameterLine, it.First), it.Second));
      _the.SentAgain.Where(it => _the.Method.NewNames.Contains(it.NewName)).Must().SequenceEqual(expected);
   }

   [XF] public void the_method_given_by_its_old_qualified_name_is_sent_again_at_the_position_of_its_name_in_the_renamed_file() =>
      _the.SentAgainAs("Total").Must().Be(_the.InTheRenamedFileAt("Sum(", "Total"));

   [XF] public void the_tuple_element_given_by_its_position_is_sent_again_at_that_position_in_the_renamed_file() =>
      _the.SentAgainAs("Later").Must().Be(_the.InTheRenamedFileAt("Second", "Later"));

   [XF] public void the_positional_property_given_by_its_old_qualified_name_is_sent_again_at_the_position_of_its_parameter_in_the_renamed_file() =>
      _the.SentAgainAs("Sideways").Must().Be(_the.InTheRenamedFileAt("Across", "Sideways"));

   [XF] public void the_compiled_type_given_by_its_name_and_kind_is_sent_again_by_its_name_and_kind() =>
      _the.Answer.Must().Contain($"{NotAttempted} Send it again as {{\"symbolName\":\"System.Math\",\"kind\":\"type\",\"newName\":\"Arithmetic\"}}");

   [XF] public void the_answer_ends_with_how_long_the_batch_ran_of_its_time_budget() =>
      _the.Answer.Split('\n').Last().Must().StartWith("The batch stopped after").Contain($"of its {TheSandboxWithTheFixtureSolution.BatchSeconds} s");

   public class and_the_first_three_renames_not_attempted_are_sent_again_as_given : When_a_batch_of_renames_runs_out_of_time
   {
      static readonly RunOnce<string> TheRenamesSentAgain = new();
      readonly string _textAfterwards;

      public and_the_first_three_renames_not_attempted_are_sent_again_as_given(TheSandboxWithTheFixtureSolution sandbox) : base(sandbox) =>
         _textAfterwards = TheRenamesSentAgain.Result(() => SendAgain(sandbox, _the));

      [XF] public void their_parameters_are_renamed_too() => _textAfterwards.Must().Be(_the.Method.Source(NewType, _the.ParametersRenamed + 3));

      static string SendAgain(TheSandboxWithTheFixtureSolution sandbox, Observed batch)
      {
         sandbox.McpServer.CallTool("rename_symbol", new { renames = batch.SentAgainAsGiven.Take(3).ToArray() });
         return File.ReadAllText(batch.Method.FileOf(NewType));
      }
   }

   /// <summary>A rename not attempted, as its section says to send it again at a position.</summary>
   sealed record SentAgainAtAPosition(string FilePath, int Line, int Column, string NewName);

   /// <summary>What the batch of renames left: its answer, and the text of the file it renamed.</summary>
   /// <param name="Answer"><c>rename_symbol</c>'s answer to the batch, whole.</param>
   /// <param name="Method">The class whose renames the batch holds, as the specification wrote it into the fixture solution's copy.</param>
   /// <param name="Sections">
   ///   The first line of each rename's section of <see cref="Answer"/>, in the batch's order: <c>Renamed</c> for each
   ///   rename the batch started, then <see cref="NotAttempted"/> for each after them.
   /// </param>
   /// <param name="Text">The renamed file's text as the batch left it, before the nested context sends renames again.</param>
   sealed record Observed(string Answer, AMethodOfManyParameters Method, IReadOnlyList<string> Sections, string Text)
   {
      /// <summary>How a rename to send again is read from its section: its property names in any case.</summary>
      static readonly JsonSerializerOptions PropertyNamesInAnyCase = new() { PropertyNameCaseInsensitive = true };

      /// <summary>How many renames the batch started: the class's, then those of the first parameters.</summary>
      public int Started => Sections.Count(it => it.StartsWithOrdinal("Renamed "));
      public int ParametersRenamed => Started - 1;

      /// <summary>The line of <see cref="Text"/> that declares the method and its parameters.</summary>
      public string ParameterLine => Text.Split('\n')[AMethodOfManyParameters.Line - 1];

      public IReadOnlyList<JsonNode> SentAgainAsGiven =>
         Sections.Where(it => it.StartsWithOrdinal(NotAttempted)).Select(it => JsonNode.Parse(it[(it.IndexOfOrdinal("Send it again as ") + "Send it again as ".Length)..])!).ToList();

      public IReadOnlyList<SentAgainAtAPosition> SentAgain =>
         SentAgainAsGiven.Select(it => it.Deserialize<SentAgainAtAPosition>(PropertyNamesInAnyCase)!).ToList();

      /// <summary>The rename not attempted that renames to <paramref name="newName"/>, as its section says to send it again.</summary>
      public SentAgainAtAPosition SentAgainAs(string newName) => SentAgain.Single(it => it.NewName == newName);

      /// <summary>A rename to <paramref name="newName"/> at the first <paramref name="name"/> in <see cref="Text"/>, in the renamed file.</summary>
      public SentAgainAtAPosition InTheRenamedFileAt(string name, string newName)
      {
         var lines = Text.Split('\n');
         var line = Array.FindIndex(lines, it => it.ContainsOrdinal(name));
         return new SentAgainAtAPosition(Method.FileOf(NewType), line + 1, lines[line].IndexOfOrdinal(name) + 1, newName);
      }
   }

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var method = new AMethodOfManyParameters(sandbox, OldType, count: 95, ATupleElement, APositionalRecord);
      var original = method.Source(OldType, renamed: 0).Split('\n');
      var pair = Array.FindIndex(original, it => it.ContainsOrdinal(ATupleElement));
      object[] renames =
      [
         new { symbolName = $"{method.Namespace}.{OldType}", newName = NewType },
         .. method.Renames(),
         new { symbolName = $"{method.Namespace}.{OldType}.Sum", newName = "Total" },
         new { filePath = method.File, line = pair + 1, column = original[pair].IndexOfOrdinal("Second") + 1, newName = "Later" },
         new { symbolName = $"{method.Namespace}.{OldType}.Corner.Across", kind = "property", newName = "Sideways" },
         new { symbolName = "System.Math", kind = "type", newName = "Arithmetic" }
      ];
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames });
      return new Observed(answer, method, FirstLinesOfTheSections(answer), File.ReadAllText(method.FileOf(NewType)));
   }

   /// <summary>The first line of each item's section of a batch's answer, under its <c>=== [N/total] label ===</c> header.</summary>
   static IReadOnlyList<string> FirstLinesOfTheSections(string answer) =>
      Regex.Matches(answer, @"^=== \[\d+/\d+\] .* ===\n(.*)$", RegexOptions.Multiline).Select(it => it.Groups[1].Value).ToList();
}
