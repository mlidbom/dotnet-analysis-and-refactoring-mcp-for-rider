#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>Where the old sname of a rename occurs, narrowed first by the word index and then by whole word.</summary>
/// <remarks>
///   Reading every file instead took 116 seconds on Rider's main thread for one rename in ClaudeTooling
///   on 2026-12-02. The index also finds longer identifiers containing the same subwords.
/// </remarks>
static class OldName
{
   public static IEnumerable<IPsiSourceFile> CandidateFiles(ISolution solution, string name) =>
      solution.GetPsiServices().WordIndex.GetFilesContainingAllSubwords(name).Where(it => it.IsValid());

   public static IEnumerable<int> Occurrences(string text, string name)
   {
      if(name.Length == 0) yield break;
      for(var index = text.IndexOf(name, StringComparison.Ordinal); index >= 0; index = text.IndexOf(name, index + name.Length, StringComparison.Ordinal))
         if(!PartOfIdentifier(index - 1) && !PartOfIdentifier(index + name.Length))
            yield return index;

      bool PartOfIdentifier(int at) => at >= 0 && at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] == '_');
   }
}
