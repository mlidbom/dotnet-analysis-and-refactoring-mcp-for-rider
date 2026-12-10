using System.Text.Json.Nodes;

namespace DotNetAnalysisAndRefactoringMcp.Specifications.Refactoring;

/// <summary>
///   What apply_quick_fix answered about the files a quick-fix of <see cref="TheFixtureAnalyzer"/> changed, added and
///   removed, by their file names.
/// </summary>
sealed record RoslynQuickFixAnswer(string[] ChangedFiles, string[] AddedFiles, string[] RemovedFiles)
{
   /// <summary>The files <paramref name="answer"/> lists; a fix that wasn't applied throws, with the whole answer.</summary>
   public static RoslynQuickFixAnswer Of(string answer)
   {
      var json = JsonNode.Parse(answer)!;
      if(json["applied"]?.GetValue<bool>() != true)
         throw new InvalidOperationException($"apply_quick_fix applied no fix:\n{answer}");

      return new RoslynQuickFixAnswer(FileNames("changedFiles"), FileNames("addedFiles"), FileNames("removedFiles"));

      string[] FileNames(string property) => json[property]!.AsArray().Select(it => Path.GetFileName((string)it!)).ToArray();
   }
}
