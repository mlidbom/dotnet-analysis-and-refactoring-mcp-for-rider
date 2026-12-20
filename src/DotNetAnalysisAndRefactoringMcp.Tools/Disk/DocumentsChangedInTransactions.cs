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
///   A record of the documents of a solution changed in ReSharper's document transactions, from the record's creation
///   until it ends, each with the text its last change gave it: what an edit changed, whichever files it was in, through
///   ReSharper's notice of every change to a document.
/// </summary>
/// <remarks>
///   <para>
///     Only the changes made in a document transaction are an edit's, as every refactoring's and quick-fix's are: Rider's
///     backend reloading a document from disk changes it outside one. Of 390 changes seen in 120 renames on 2026-12-03,
///     the 240 the renames made were in one, and the 150 made while their saves went on were not, 144 of them right after
///     Rider's backend applied a change on disk. A transaction rolled back, as a rename refused for a conflict is, takes
///     the document back to its text before, which its file holds.
///   </para>
///   <para>
///     An edit can change files other than the one it was asked about: a quick-fix of a Roslyn analyzer's warning that
///     adds a line to another file, or a fix that makes a member declared elsewhere public. Until 2026-12-10,
///     <c>apply_quick_fix</c> compared the text of the file it was asked about alone, and answered such a fix with no
///     changed files.
///   </para>
/// </remarks>
sealed class DocumentsChangedInTransactions
{
   readonly LifetimeDefinition _recording;
   readonly SolutionDocumentTransactionManager _transactions;
   readonly IThreadShared<Dictionary<IDocument, DocumentEdit>> _texts = ThreadShared.New(new Dictionary<IDocument, DocumentEdit>());

   /// <param name="solution">The solution whose documents are recorded.</param>
   /// <param name="lifetime">The record ends with it at the latest.</param>
   public DocumentsChangedInTransactions(ISolution solution, Lifetime lifetime)
   {
      _transactions = solution.GetComponent<SolutionDocumentTransactionManager>();
      _recording = lifetime.CreateNested();
      solution.GetComponent<SolutionDocumentChangeEventsAggregator>().BeforeAnyDocumentChanged.Advise(_recording.Lifetime, Record);
   }

   /// <summary>The files of the documents changed so far, by their full paths, without ending the record.</summary>
   public IReadOnlyList<string> Files => _texts.Locked(it => it.Keys.Select(document => document.Moniker).ToList());

   /// <summary>Ends the record and returns each document's text before its first change and after its last.</summary>
   public Dictionary<IDocument, DocumentEdit> End()
   {
      _recording.Terminate();
      return _texts.Locked(it => new Dictionary<IDocument, DocumentEdit>(it));
   }

   void Record(DocumentChange change)
   {
      if(_transactions.CurrentTransaction == null) return;

      var text = change.Document.GetText();
      var after = TextAfter(change, text);
      _texts.Locked(it =>
      {
         it[change.Document] = it.TryGetValue(change.Document, out var previous)
                                  ? new DocumentEdit(previous.Before, after, previous.HadBackup)
                                  : new DocumentEdit(text, after, SafeWrite.IsUnderWay(change.Document.Moniker));
      });
   }

   /// <summary>The text of the document once <paramref name="change"/> is made to its <paramref name="text"/>.</summary>
   static string TextAfter(DocumentChange change, string text) =>
      text.Substring(0, change.StartOffset) + change.NewText + text.Substring(change.StartOffset + change.OldLength);
}
