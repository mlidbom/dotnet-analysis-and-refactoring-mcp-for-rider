using Compze.Internals.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   Renames of a method's 60 parameters, a call each, the file read right after each answer, as an agent reads it next:
///   sharing it only with readers, as <see cref="File.ReadAllText(string)"/> does.
/// </summary>
/// <remarks>
///   Rider's frontend saves each rename a while after Rider made it, emptying the file before it writes the text. Until
///   2026-12-03 an answer could come before it had, warning that the file didn't hold the rename, which it did a moment
///   later, and a read right after the answer found the text before the rename, an empty file, or the file held by
///   Rider: <c>tests/live_save_window.py</c> showed the warning in each of five runs of up to 60 renames.
/// </remarks>
public class When_renaming_the_parameters_of_a_method_a_call_each(TheSandboxWithTheFixtureSolution sandbox)
{
   const int Count = 60;

   static readonly RunOnce<Observed> Once = new();
   readonly Observed _the = Once.Result(() => Rename(sandbox));

   [XF] public void no_answer_warns_that_the_file_doesnt_hold_its_rename() =>
      _the.AnswersThatWarn.Must().HaveCount(0);

   [XF] public void a_read_right_after_each_answer_finds_its_rename_in_the_file() =>
      _the.ReadsWithoutTheirRename.Must().HaveCount(0);

   /// <param name="AnswersThatWarn">The answers with a WARNING, each after the number of its rename.</param>
   /// <param name="ReadsWithoutTheirRename">What each read that didn't find its rename found, after the number of its rename.</param>
   sealed record Observed(IReadOnlyList<string> AnswersThatWarn, IReadOnlyList<string> ReadsWithoutTheirRename);

   static Observed Rename(TheSandboxWithTheFixtureSolution sandbox)
   {
      var method = new AMethodOfManyParameters(sandbox, "ParametersRenamedOneByOne", Count);
      var answersThatWarn = new List<string>();
      var readsWithoutTheirRename = new List<string>();
      for(var index = 0; index < Count; index++)
      {
         var line = method.Source(method.Type, renamed: index).Split('\n')[AMethodOfManyParameters.Line - 1];
         var answer = sandbox.McpServer.CallTool("rename_symbol", new
         {
            filePath = method.File,
            line = AMethodOfManyParameters.Line,
            column = AMethodOfManyParameters.ColumnOf(line, method.OldNames[index]),
            newName = method.NewNames[index]
         });
         var read = ReadRightAway(method.File);
         if(answer.ContainsOrdinal("WARNING")) answersThatWarn.Add($"rename {index + 1}: {answer}");
         if(read != method.Source(method.Type, renamed: index + 1)) readsWithoutTheirRename.Add($"rename {index + 1}: {WhatItFound(read, method, index)}");
      }

      return new Observed(answersThatWarn, readsWithoutTheirRename);
   }

   static string ReadRightAway(string file)
   {
      try
      {
         return File.ReadAllText(file);
      }
      catch(IOException exception)
      {
         return exception.Message;
      }
   }

   static string WhatItFound(string read, AMethodOfManyParameters method, int index) =>
      read.Length == 0 ? "the file empty"
      : read == method.Source(method.Type, renamed: index) ? "the text before the rename"
      : read;
}
