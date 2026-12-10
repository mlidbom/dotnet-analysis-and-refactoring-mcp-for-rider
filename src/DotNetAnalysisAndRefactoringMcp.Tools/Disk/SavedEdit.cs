#nullable enable
using System.Collections.Generic;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   What became of the files an edit changed once the call saved them: those Rider hadn't saved in time, those that,
///   saved, don't hold the edit's result, and the failure, if one kept the call from saving or moving them.
/// </summary>
sealed class SavedEdit(List<DocumentNotSaved> notSaved, List<FileNotTheEditsResult> notTheEditsResult, FailureAfterTheEdit? failure = null)
{
   public static SavedEdit Nothing => new([], []);

   public List<DocumentNotSaved> NotSaved { get; } = notSaved;
   public List<FileNotTheEditsResult> NotTheEditsResult { get; } = notTheEditsResult;

   /// <summary>The failure that kept the call from saving or moving the edit's files: then nothing tells whether the files on disk hold the edit.</summary>
   public FailureAfterTheEdit? Failure { get; } = failure;

   /// <summary>Whether the files on disk are known to hold the edit: none unsaved, none holding another text, and no failure.</summary>
   public bool Verified => NotSaved.Count == 0 && NotTheEditsResult.Count == 0 && Failure == null;

   /// <summary>What became of the files, with the <paramref name="failureAfterTheSave"/>, in moving them.</summary>
   public SavedEdit With(FailureAfterTheEdit failureAfterTheSave) => new(NotSaved, NotTheEditsResult, failureAfterTheSave);
}
