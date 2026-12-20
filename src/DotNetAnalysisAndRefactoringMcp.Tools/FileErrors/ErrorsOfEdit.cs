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
///   New errors and cref warnings in the documents an edit changed. Listen only during its main-thread work.
///   A refactoring changes the tree first, while a Roslyn fix can edit the document directly.
///   Read each original tree just once, whichever notification comes first.
/// </summary>
sealed class ErrorsOfEdit(ISolution solution, TimeSpan? budget)
{
   const int Limit = 10;
   readonly ISolution _solution = solution;
   readonly TimeSpan _budget = budget ?? TimeSpan.FromSeconds(1);
   readonly Stopwatch _time = new();
   readonly Dictionary<IDocument, Original> _originals = [];
   readonly Dictionary<string, List<DiagnosticEntry>> _errors = new(StringComparer.OrdinalIgnoreCase);
   readonly HashSet<IDocument> _changed = [];
   readonly SkippedElements _skipped = new();
   bool _incomplete;
   bool _stopped;

   public TimeSpan Elapsed => _time.Elapsed;

   public T During<T>(Func<T> edit)
   {
      var files = _solution.GetPsiServices().Files;
      T result;
      using(var listening = new LifetimeDefinition())
      {
         var transactions = _solution.GetComponent<SolutionDocumentTransactionManager>();
         _solution.GetComponent<SolutionDocumentChangeEventsAggregator>().BeforeAnyDocumentChanged.Advise(listening.Lifetime, change =>
         {
            if(transactions.CurrentTransaction == null || _stopped) return;
            BeforeDocumentChange(change);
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
      _solution.GetPsiServices().Files.CommitAllDocuments();
      foreach(var document in _changed)
      {
         if(Stop()) break;
         _skipped.Guard(document.Moniker, () => After(document));
      }
      _time.Stop();
      _changed.Clear();
   }

   void BeforeTreeChange(ITreeNode node) => Before(node.GetSourceFile());

   void BeforeDocumentChange(DocumentChange change)
   {
      var document = change.Document;
      _changed.Add(document);
      if(!_originals.ContainsKey(document)) Before(document.GetPsiSourceFile(_solution));
      if(!_originals.TryGetValue(document, out var before) || !before.HasErrors) return;
      _time.Start();
      before.Follow(change, Stop);
      _time.Stop();
   }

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
      if(document.GetPsiSourceFile(_solution) is not {} file || before.Incomplete) return;
      var after = SourceErrors.Inspect(file, Stop);
      _incomplete |= after.Incomplete;
      var diagnostics = before.NewErrors(after).Take(Limit + 1).ToList();
      if(diagnostics.Count > 0) _errors.Add(path, diagnostics);
   }

   bool Stop() => _stopped |= Elapsed >= _budget;

   public IEnumerable<string> Warnings(SolutionRoot root, IReadOnlyList<FileMove>? moves)
   {
      if(_errors.Count > 0)
      {
         yield return $"WARNING: Rider found new {Findings()} in the files this edit changed.";
         var count = 0;
         foreach(var entry in _errors)
         {
            var path = entry.Key;
            var moved = moves?.FirstOrDefault(it => it.Made && string.Equals(it.From, path, StringComparison.OrdinalIgnoreCase));
            foreach(var error in entry.Value)
            {
               if(++count <= Limit) yield return $"  {root.Relative(moved?.To ?? path)}:{error.Line}:{error.Column} {error.Message}";
            }
         }
         if(count > Limit) yield return $"  Showing only the first {Limit} diagnostics.";
      }
      if(_stopped) yield return "WARNING: checking for new errors reached its time limit. Some files or errors may be missing.";
      if(_incomplete) yield return "WARNING: Rider could not check every changed file for new errors.";
      if(_skipped.Line is {} skipped) yield return "WARNING: checking for new errors, " + skipped;
   }

   string Findings()
   {
      var diagnostics = _errors.Values.SelectMany(it => it).ToList();
      if(diagnostics.All(it => it.Cref == null)) return "errors";
      return diagnostics.All(it => it.Cref != null) ? "cref warnings" : "errors and cref warnings";
   }

   sealed class Original(string text, FileReport report)
   {
      public string Text { get; } = text;
      public bool Incomplete { get; } = report.Incomplete;
      readonly List<DiagnosticEntry> _errors = [.. report.ErrorsAndCrefWarnings];
      public bool HasErrors => _errors.Count > 0;

      /// <summary>Follow an existing error through insertions, including a new, identical error above it.</summary>
      public void Follow(DocumentChange change, Func<bool> stop)
      {
         foreach(var error in _errors)
         {
            if(stop()) return;
            if(error.Offset < change.StartOffset) continue;
            if(error.Offset < change.StartOffset + change.OldLength) error.Offset = -1;
            else error.Offset += change.NewLength - change.OldLength;
         }
      }

      /// <summary>For overwritten ranges, only the original diagnostic and text survive for comparison.</summary>
      public IEnumerable<DiagnosticEntry> NewErrors(FileReport after)
      {
         HashSet<(int, string)> tracked = [.. _errors.Where(it => it.Offset >= 0).Select(it => (it.Offset, it.Message))];
         var replaced = _errors.Where(it => it.Offset < 0).GroupBy(it => it.ComparisonKey).ToDictionary(it => it.Key, it => it.Count());
         foreach(var error in after.ErrorsAndCrefWarnings)
         {
            if(tracked.Remove((error.Offset, error.Message))) continue;
            var key = error.ComparisonKey;
            if(replaced.TryGetValue(key, out var count) && count > 0) replaced[key] = count - 1;
            else yield return error;
         }
      }
   }
}
