using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   A batch of the most renames a batch takes, 100: a class, then each of its method's 98 parameters, then the method
///   by its old qualified name. They take more than the sandbox's <see cref="TheSandboxWithTheFixtureSolution.BatchSeconds"/>:
///   a parameter's rename took 0.18 to 0.24 seconds on 2026-12-03, and the disk sync before each waits 0.1 seconds alone.
/// </summary>
public class When_a_batch_of_renames_runs_out_of_time(TheSandboxWithTheFixtureSolution sandbox)
{
   const string OldType = "ManyParameters";
   const string NewType = "ManyCoordinates";
   const string NotAttempted = "Not attempted: the batch stopped to answer in time.";

   static Observed? _observed;
   readonly Observed _the = _observed ??= Rename(sandbox);

   [XF] public void the_class_is_renamed_with_its_file() =>
      new { FirstSection = _the.Sections[0], OldFileExists = File.Exists(_the.Method.FileOf(OldType)) }.Must()
         .Satisfy(it => it.FirstSection.StartsWith("Renamed ") && it.FirstSection.Contains($"{_the.Method.Namespace}.{OldType} to {NewType}") && !it.OldFileExists);

   [XF] public void the_renames_it_started_come_first_and_every_one_after_them_was_not_attempted() =>
      _the.Sections.Must().Satisfy(it => it.SkipWhile(section => section.StartsWith("Renamed ")).All(section => section.StartsWith(NotAttempted)));

   [XF] public void it_starts_renames_of_parameters_and_stops_before_the_last_parameter() =>
      _the.Started.Must().BeGreaterThan(1).BeLessThan(_the.Method.OldNames.Length + 1);

   [XF] public void the_file_holds_the_new_names_of_the_parameters_renamed_and_the_old_names_of_the_rest() =>
      _the.Text.Must().Be(_the.Method.Source(NewType, _the.ParametersRenamed));

   [XF] public void each_parameter_not_attempted_is_sent_again_at_its_position_in_the_renamed_file_now()
   {
      var expected = _the.Method.OldNames.Zip(_the.Method.NewNames).Skip(_the.ParametersRenamed)
                         .Select(it => new SentAgain(_the.Method.FileOf(NewType), AMethodOfManyParameters.Line, AMethodOfManyParameters.ColumnOf(_the.ParameterLine, it.First), it.Second));
      _the.SentAgain.SkipLast(1).Must().SequenceEqual(expected);
   }

   [XF] public void the_method_given_by_its_old_qualified_name_is_sent_again_at_the_position_of_its_name_in_the_renamed_file() =>
      _the.SentAgain.Last().Must()
          .Be(new SentAgain(_the.Method.FileOf(NewType), AMethodOfManyParameters.Line, _the.ParameterLine.IndexOf("Sum(", StringComparison.Ordinal) + 1, "Total"));

   [XF] public void the_answer_ends_with_how_long_the_batch_ran_of_its_time_budget() =>
      _the.Answer.Split('\n').Last().Must().StartWith("The batch stopped after").Contain($"of its {TheSandboxWithTheFixtureSolution.BatchSeconds} s");

   public class and_the_first_three_renames_not_attempted_are_sent_again_as_given : When_a_batch_of_renames_runs_out_of_time
   {
      static string? _textAfterwards;

      public and_the_first_three_renames_not_attempted_are_sent_again_as_given(TheSandboxWithTheFixtureSolution sandbox) : base(sandbox) =>
         _textAfterwards ??= SendAgain(sandbox, _the);

      [XF] public void their_parameters_are_renamed_too() => _textAfterwards.Must().Be(_the.Method.Source(NewType, _the.ParametersRenamed + 3));

      static string SendAgain(TheSandboxWithTheFixtureSolution sandbox, Observed batch)
      {
         sandbox.McpServer.CallTool("rename_symbol", new { renames = batch.SentAgainAsGiven.Take(3).ToArray() });
         return File.ReadAllText(batch.Method.FileOf(NewType));
      }
   }

   /// <summary>A rename not attempted, as its section says to send it again.</summary>
   sealed record SentAgain(string FilePath, int Line, int Column, string NewName);

   /// <param name="Text">The renamed file's text as the batch left it, before the nested context sends renames again.</param>
   sealed record Observed(string Answer, AMethodOfManyParameters Method, IReadOnlyList<string> Sections, string Text)
   {
      /// <summary>How many renames the batch started: the class's, then those of the first parameters.</summary>
      public int Started => Sections.Count(it => it.StartsWith("Renamed "));
      public int ParametersRenamed => Started - 1;

      /// <summary>The line of <see cref="Text"/> that declares the method and its parameters.</summary>
      public string ParameterLine => Text.Split('\n')[AMethodOfManyParameters.Line - 1];

      public IReadOnlyList<JsonNode> SentAgainAsGiven =>
         Sections.Where(it => it.StartsWith(NotAttempted)).Select(it => JsonNode.Parse(it[(it.IndexOf("Send it again as ", StringComparison.Ordinal) + "Send it again as ".Length)..])!).ToList();

      public IReadOnlyList<SentAgain> SentAgain =>
         SentAgainAsGiven.Select(it => it.Deserialize<SentAgain>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!).ToList();
   }

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var method = new AMethodOfManyParameters(sandbox, OldType, count: 98);
      object[] renames =
      [
         new { symbolName = $"{method.Namespace}.{OldType}", newName = NewType },
         .. method.Renames(),
         new { symbolName = $"{method.Namespace}.{OldType}.Sum", newName = "Total" }
      ];
      var answer = sandbox.McpServer.CallTool("rename_symbol", new { renames });
      return new Observed(answer, method, FirstLinesOfTheSections(answer), File.ReadAllText(method.FileOf(NewType)));
   }

   /// <summary>The first line of each item's section of a batch's answer, under its <c>=== [N/total] label ===</c> header.</summary>
   static IReadOnlyList<string> FirstLinesOfTheSections(string answer) =>
      Regex.Matches(answer, @"^=== \[\d+/\d+\] .* ===\n(.*)$", RegexOptions.Multiline).Select(it => it.Groups[1].Value).ToList();
}
