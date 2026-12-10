using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Threading;
using JetBrains.DocumentManagers;
using JetBrains.DocumentManagers.Transactions;
using JetBrains.DocumentModel;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   The documents of one edit's solution that its save must know of: those unsaved as the edit begins, whose unsaved
///   text is someone's work in progress, which the save leaves alone; and, from then until the save begins, a record of
///   the documents the edit changes, each with the text it gives them, through ReSharper's notice of every change to a
///   document.
/// </summary>
/// <remarks>
///   <para>
///     Rider's copy of a document doesn't keep the edit's text until its file holds it: Rider's backend can reload it
///     from disk meanwhile, taking in a change on disk from the save before, so that the copy goes back to the text
///     before the edit, or reading the file while the frontend writes it (<see cref="SafeWrite"/>), so that the copy is
///     empty. A document reloaded so before the save began didn't look unsaved, so the call didn't wait for its file,
///     and answered before Rider had written it: in 1 of 60 renames of <c>tests/live_save_window.py</c> on 2026-12-03,
///     the backend reloaded the document 24 ms after the rename, and the answer came as the frontend began writing it.
///   </para>
///   <para>
///     So only the changes made in a document transaction are the edit's, as every refactoring's are: a reload from disk
///     is made outside one. Of 390 changes seen in 120 renames on 2026-12-03, the 240 the renames made were in one, and
///     the 150 made while their saves went on were not, 144 of them right after Rider's backend applied a change on
///     disk. A transaction rolled back, as a rename refused for a conflict is, takes the document back to its text
///     before, which its file holds.
///   </para>
/// </remarks>
sealed class DocumentsOfAnEdit
{
   readonly LifetimeDefinition _recording;
   readonly SolutionDocumentTransactionManager _transactions;
   readonly IThreadShared<Dictionary<IDocument, string>> _editsTexts = ThreadShared.New(new Dictionary<IDocument, string>());

   /// <param name="unsaved">The documents unsaved as the edit begins.</param>
   /// <param name="solution">The solution the edit changes.</param>
   /// <param name="lifetime">The tool call making the edit: the record ends with it at the latest.</param>
   public DocumentsOfAnEdit(List<IDocument> unsaved, ISolution solution, Lifetime lifetime)
   {
      UnsavedAsItBegan = unsaved;
      _transactions = solution.GetComponent<SolutionDocumentTransactionManager>();
      _recording = lifetime.CreateNested();
      solution.GetComponent<SolutionDocumentChangeEventsAggregator>().BeforeAnyDocumentChanged.Advise(_recording.Lifetime, Record);
   }

   /// <summary>The documents unsaved as the edit began.</summary>
   public List<IDocument> UnsavedAsItBegan { get; }

   /// <summary>The files of the documents the edit has changed, by their paths, without ending the record.</summary>
   public IReadOnlyList<string> ChangedFiles => _editsTexts.Locked(it => it.Keys.Select(document => document.Moniker).ToList());

   /// <summary>Ends the record, and returns the documents the edit changed, each with the text it gave it.</summary>
   public Dictionary<IDocument, string> ChangedByIt()
   {
      _recording.Terminate();
      return _editsTexts.Locked(it => new Dictionary<IDocument, string>(it));
   }

   void Record(DocumentChange change)
   {
      if(_transactions.CurrentTransaction == null) return;

      var textAfter = TextAfter(change, change.Document.GetText());
      _editsTexts.Locked(it => it[change.Document] = textAfter);
   }

   /// <summary>The text of the document once <paramref name="change"/> is made to its <paramref name="text"/>.</summary>
   static string TextAfter(DocumentChange change, string text) =>
      text.Substring(0, change.StartOffset) + change.NewText + text.Substring(change.StartOffset + change.OldLength);
}
