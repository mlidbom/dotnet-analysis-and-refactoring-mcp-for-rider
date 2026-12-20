#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Disk;
using JetBrains.DocumentManagers.Transactions;
using JetBrains.DocumentModel;
using JetBrains.DocumentModel.Transactions;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Transactions;
using JetBrains.ReSharper.Resources.Shell;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   The PSI transaction an edit tool's refactoring runs in, as a <see cref="System.Transactions.TransactionScope"/> runs:
///   committed as it ends if the edit was <see cref="Complete"/>d, and otherwise rolled back, as a dry run's always is.
///   After a rollback, ReSharper parses the files it changed anew from their documents.
/// </summary>
/// <remarks>
///   <para>
///     Until 2026-12-08 it committed as it ended whatever had happened, so a refactoring that threw partway left half an
///     edit, which Rider then saved: a move of a type whose source generator was running at the time left the type's
///     namespace changed, and the files that use it without the using they then need, so the build broke.
///   </para>
///   <para>
///     A rollback restores the files' text, but the trees it leaves have lost the references of their doc comments: the
///     rename that followed a dry run renamed every use of a type parameter in code, and none of its
///     <c>&lt;typeparamref&gt;</c> tags, however long after the dry run it came (Compze's <c>TeventApplyingPart</c>,
///     2026-11-18).
///   </para>
/// </remarks>
sealed class EditTransaction : IDisposable
{
   readonly IPsiServices _psiServices;
   readonly PsiTransactionCookie _cookie;
   readonly bool _isADryRun;
   bool _isComplete;
   IReadOnlyList<IPsiSourceFile>? _changedBeforeTheRollback;

   EditTransaction(IPsiServices psiServices, string name, bool isADryRun)
   {
      _psiServices = psiServices;
      _isADryRun = isADryRun;
      _cookie = isADryRun
                   ? PsiTransactionCookie.CreateTemporaryChangeCookie(psiServices, name)
                   : PsiTransactionCookie.CreateAutoCommitCookieWithCachesUpdate(psiServices, name);
   }

   /// <summary>A transaction named <paramref name="name"/>, which a dry run rolls back when it ends.</summary>
   public static EditTransaction Begin(IPsiServices psiServices, string name, bool dryRun) => new(psiServices, name, dryRun);

   /// <summary>The files whose text the transaction has changed so far.</summary>
   /// <remarks>
   ///   Not every file of its <see cref="IPsiTransaction.AffectedFiles"/>: those count a file for ReSharper's symbol cache
   ///   binding its declarations anew too, which it did in the call after a dry run for every file the dry run had
   ///   rolled back, so that until 2026-11-25 a rename listed the previous rename's files as its own.
   /// </remarks>
   public IReadOnlyList<IPsiSourceFile> ChangedFiles => _changedBeforeTheRollback ?? FilesWhoseTextChanged();

   /// <summary>The changes that take each edited document back to its original text, last edit first.</summary>
   public Dictionary<IDocument, List<DocumentChange>> RollbackChanges => TheDocumentTransaction.GetCurrentRollbackChanges();

   /// <summary>
   ///   Runs <paramref name="refactoring"/>, ReSharper's own code, in the transaction. What it throws is thrown again as a
   ///   <see cref="RolledBackEdit"/>, which tells the caller that nothing was changed, and <paramref name="whenItThrows"/>,
   ///   if any: the transaction, not <see cref="Complete"/>d, rolls back as it ends.
   /// </summary>
   public T Run<T>(Func<T> refactoring, string? whenItThrows = null)
   {
      try
      {
         return refactoring();
      }
      catch(Exception exception)
      {
         throw new RolledBackEdit(exception, whenItThrows);
      }
   }

   /// <inheritdoc cref="Run{T}"/>
   public void Run(Action refactoring) => Run(() =>
   {
      refactoring();
      return true;
   });

   /// <summary>Marks the edit as whole: the transaction commits as it ends, unless it is a dry run's.</summary>
   public void Complete() => _isComplete = true;

   public void Dispose()
   {
      if(_isADryRun || !_isComplete)
      {
         _changedBeforeTheRollback = ChangedFiles;
         _cookie.Rollback();
      }
      else DocumentsOfOneFile.Align(_psiServices.Solution, RollbackChanges.Keys);

      _cookie.Dispose();
      if(_changedBeforeTheRollback is { } rolledBack) RebuildTheTreesOf(rolledBack);
   }

   IReadOnlyList<IPsiSourceFile> FilesWhoseTextChanged()
   {
      var affectedFiles = ThePsiTransaction.AffectedFiles;
      var changesARollbackUndoes = RollbackChanges;
      return [.. affectedFiles.Where(it => changesARollbackUndoes.ContainsKey(it.Document))];
   }

   IPsiTransaction ThePsiTransaction => _psiServices.Transactions.Current ?? throw new InvalidOperationException("No PSI transaction is open.");

   /// <summary>
   ///   The transaction of the documents' text, which <see cref="IPsiTransactions.StartTransaction"/> opens with the PSI
   ///   transaction.
   /// </summary>
   DocumentTransaction TheDocumentTransaction =>
      _psiServices.Solution.GetComponent<SolutionDocumentTransactionManager>().CurrentTransaction
         ?? throw new InvalidOperationException("No document transaction is open, which the PSI transaction opens with it.");

   void RebuildTheTreesOf(IEnumerable<IPsiSourceFile> files)
   {
      using var writing = WriteLockCookie.Create();
      foreach(var file in files) _psiServices.Files.InvalidatePsiFilesCache(file);
   }
}
