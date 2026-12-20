#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   What became of the files an edit changed once the call saved them: those Rider hadn't saved in time, those that,
///   saved, don't hold the edit's result, and the failure, if one kept the call from saving or moving them.
/// </summary>
sealed class SavedEdit(IReadOnlyCollection<FileSave> saves, List<DocumentNotSaved> notSaved, List<FileNotTheEditsResult> notTheEditsResult, FailureAfterTheEdit? failure = null)
{
   public static SavedEdit Nothing => new([], [], []);

   public List<DocumentNotSaved> NotSaved { get; } = notSaved;
   public List<FileNotTheEditsResult> NotTheEditsResult { get; } = notTheEditsResult;

   /// <summary>The failure that kept the call from saving or moving the edit's files.</summary>
   public FailureAfterTheEdit? Failure { get; } = failure;

   /// <summary>Whether the files on disk are known to hold the edit: none unsaved, none holding another text, and no failure.</summary>
   public bool Verified => NotSaved.Count == 0 && NotTheEditsResult.Count == 0 && Failure == null;

   /// <summary>A document already unsaved before the edit is absent from the saves. Leave its file in place.</summary>
   public string? VerifiedTextOf(string file)
   {
      if(Failure != null || NotTheEditsResult.Any(it => string.Equals(it.File, file, StringComparison.OrdinalIgnoreCase))) return null;
      var save = saves.FirstOrDefault(it => string.Equals(it.File, file, StringComparison.OrdinalIgnoreCase));
      return save?.Look() == FileSaveState.Done ? save.EditsText : null;
   }

   /// <summary>What became of the files, with the <paramref name="failureAfterTheSave"/>, in moving them.</summary>
   public SavedEdit With(FailureAfterTheEdit failureAfterTheSave) => new(saves, NotSaved, NotTheEditsResult, failureAfterTheSave);
}
