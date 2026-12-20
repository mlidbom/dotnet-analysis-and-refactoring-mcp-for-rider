#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Disk;
using JetBrains.DocumentManagers;
using JetBrains.DocumentManagers.Transactions;
using JetBrains.DocumentModel;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp.FileErrors;

/// <summary>
///   New errors in the documents an edit changed. Listen only during its main-thread work.
///   A refactoring changes the tree first, while a Roslyn fix can edit the document directly.
///   Read each original tree just once, whichever notification comes first.
/// </summary>
sealed class ErrorsOfEdit(ISolution solution, TimeSpan? budget)
{
   const int Limit = 10;
   readonly TimeSpan _budget = budget ?? TimeSpan.FromSeconds(1);
   readonly Stopwatch _time = new();
   readonly Dictionary<IDocument, Original> _originals = [];
   readonly Dictionary<string, List<string>> _errors = new(StringComparer.OrdinalIgnoreCase);
   readonly HashSet<IDocument> _changed = [];
   readonly SkippedElements _skipped = new();
   bool _incomplete;
   bool _stopped;

   public TimeSpan Elapsed => _time.Elapsed;

   public T During<T>(Func<T> edit)
   {
      var files = solution.GetPsiServices().Files;
      T result;
      using(var listening = new LifetimeDefinition())
      {
         var transactions = solution.GetComponent<SolutionDocumentTransactionManager>();
         solution.GetComponent<SolutionDocumentChangeEventsAggregator>().BeforeAnyDocumentChanged.Advise(listening.Lifetime, change =>
         {
            if(transactions.CurrentTransaction == null || _stopped) return;
            _changed.Add(change.Document);
            if(!_originals.ContainsKey(change.Document)) Before(change.Document.GetPsiSourceFile(solution));
         });
         files.BeforePhysicalPsiChanged += BeforeTreeChange;
         try { result = edit(); }
         finally { files.BeforePhysicalPsiChanged -= BeforeTreeChange; }
      }
      if(_changed.Count > 0 && !_stopped) CheckChangedDocuments();
      return result;
   }

   /// <summary>A Roslyn fix can leave the document ahead of the tree that <see cref="SourceErrors.Inspect(IPsiSourceFile,Func{bool})"/> reads.</summary>
   void CheckChangedDocuments()
   {
      _time.Start();
      solution.GetPsiServices().Files.CommitAllDocuments();
      foreach(var document in _changed)
      {
         if(Stop()) break;
         _skipped.Guard(document.Moniker, () => After(document));
      }
      _time.Stop();
      _changed.Clear();
   }

   void BeforeTreeChange(ITreeNode node) => Before(node.GetSourceFile());

   void Before(IPsiSourceFile? file)
   {
      if(_stopped || file == null || _originals.ContainsKey(file.Document)) return;
      _time.Start();
      _skipped.Guard(() => file.GetLocation().Name, () =>
      {
         if(Stop()) return;
         var report = SourceErrors.Inspect(file, Stop);
         _incomplete |= report.Incomplete;
         _originals.Add(file.Document, new Original(file.Document.GetText(), report));
      });
      _time.Stop();
   }

   void After(IDocument document)
   {
      var path = document.Moniker;
      _errors.Remove(path);
      if(!_originals.TryGetValue(document, out var before) || before.Text == document.GetText()) return;
      if(document.GetPsiSourceFile(solution) is not {} file || before.Report.Incomplete) return;
      var after = SourceErrors.Inspect(file, Stop);
      _incomplete |= after.Incomplete;
      var lines = before.NewErrors(after).Select(it => $"{it.Line}:{it.Column} {it.Message}").Take(Limit + 1).ToList();
      if(lines.Count > 0) _errors.Add(path, lines);
   }

   bool Stop() => _stopped |= Elapsed >= _budget;

   public IEnumerable<string> Warnings(SolutionRoot root, IReadOnlyList<FileMove>? moves)
   {
      if(_errors.Count > 0)
      {
         yield return "WARNING: Rider found new errors in the files this edit changed.";
         var count = 0;
         foreach(var entry in _errors)
         {
            var path = entry.Key;
            var moved = moves?.FirstOrDefault(it => it.Made && string.Equals(it.From, path, StringComparison.OrdinalIgnoreCase));
            foreach(var error in entry.Value)
            {
               if(++count <= Limit) yield return $"  {root.Relative(moved?.To ?? path)}:{error}";
            }
         }
         if(count > Limit) yield return $"  Showing only the first {Limit} errors.";
      }
      if(_stopped) yield return "WARNING: checking for new errors reached its time limit. Some files or errors may be missing.";
      if(_incomplete) yield return "WARNING: Rider could not check every changed file for new errors.";
      if(_skipped.Line is {} skipped) yield return "WARNING: checking for new errors, " + skipped;
   }

   sealed class Original(string text, FileReport report)
   {
      public string Text { get; } = text;
      public FileReport Report { get; } = report;

      /// <summary>An edit can shift lines and columns. Each original error accounts for one occurrence.</summary>
      public IEnumerable<DiagnosticEntry> NewErrors(FileReport after)
      {
         var existing = Report.Errors.GroupBy(it => (it.Message, it.Text)).ToDictionary(it => it.Key, it => it.Count());
         foreach(var error in after.Errors)
         {
            var key = (error.Message, error.Text);
            if(existing.TryGetValue(key, out var count) && count > 0) existing[key] = count - 1;
            else yield return error;
         }
      }
   }
}
