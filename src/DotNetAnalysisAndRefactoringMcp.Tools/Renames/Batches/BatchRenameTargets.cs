using System.Collections.Generic;
using JetBrains.ProjectModel;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches;

/// <summary>All targets resolved at the start of a batch, following edits in the documents and moves on disk.</summary>
sealed class BatchRenameTargets
{
   readonly List<BatchRenameTarget> _targets = [];

   public void Add(BatchRenameTarget target) => _targets.Add(target);

   public void TrackInCurrentDocuments(ISolution solution)
   {
      foreach(var target in _targets) target.Site?.TrackInCurrentDocument(solution);
   }

   /// <summary>
   ///   Read the markers while ReSharper still applies each change to their ranges. Committing a large
   ///   edit can replace the whole document in one change, invalidating every marker inside it.
   /// </summary>
   public void RememberPositionsBeforeCommit()
   {
      foreach(var target in _targets) target.Site?.RememberEditedRange();
   }

   public void Follow(RenamedFile file)
   {
      foreach(var target in _targets) target.Follow(file);
   }
}
