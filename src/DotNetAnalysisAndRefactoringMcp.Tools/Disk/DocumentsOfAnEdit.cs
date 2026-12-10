using System.Collections.Generic;
using JetBrains.DocumentModel;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   The documents of one edit's solution that its save must know of: those unsaved as the edit begins, whose unsaved
///   text is someone's work in progress, which the save leaves alone; and, from then until the save begins, a record of
///   the documents the edit changes, each with the text it gives them (<see cref="DocumentsChangedInTransactions"/>).
/// </summary>
/// <remarks>
///   Rider's copy of a document doesn't keep the edit's text until its file holds it: Rider's backend can reload it from
///   disk meanwhile, taking in a change on disk from the save before, so that the copy goes back to the text before the
///   edit, or reading the file while the frontend writes it (<see cref="SafeWrite"/>), so that the copy is empty. A
///   document reloaded so before the save began didn't look unsaved, so the call didn't wait for its file, and answered
///   before Rider had written it: in 1 of 60 renames of <c>tests/live_save_window.py</c> on 2026-12-03, the backend
///   reloaded the document 24 ms after the rename, and the answer came as the frontend began writing it. So the save
///   goes by the record of the edit's changes, not by which documents look unsaved.
/// </remarks>
sealed class DocumentsOfAnEdit
{
   readonly DocumentsChangedInTransactions _changed;

   /// <param name="unsaved">The documents unsaved as the edit begins.</param>
   /// <param name="solution">The solution the edit changes.</param>
   /// <param name="lifetime">The tool call making the edit: the record ends with it at the latest.</param>
   public DocumentsOfAnEdit(List<IDocument> unsaved, ISolution solution, Lifetime lifetime)
   {
      UnsavedAsItBegan = unsaved;
      _changed = new DocumentsChangedInTransactions(solution, lifetime);
   }

   /// <summary>The documents unsaved as the edit began.</summary>
   public List<IDocument> UnsavedAsItBegan { get; }

   /// <summary>The files of the documents the edit has changed, by their paths, without ending the record.</summary>
   public IReadOnlyList<string> ChangedFiles => _changed.Files;

   /// <summary>Ends the record, and returns the documents the edit changed, each with the text it gave it.</summary>
   public Dictionary<IDocument, string> ChangedByIt() => _changed.End();
}
