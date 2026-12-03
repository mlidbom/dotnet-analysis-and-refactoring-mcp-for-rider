using System;
using System.Threading.Tasks;
using JetBrains.Application;
using JetBrains.Application.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   One tool call's execution: interruptible PSI reads and optional main-thread continuations against committed
///   documents, for as long as the call lives.
/// </summary>
public sealed class McpToolExecution
{
   readonly IShellLocks _locks;
   readonly IReadConstraint _committed;
   readonly ISolution _solution;

   public McpToolExecution(Lifetime lifetime, IShellLocks locks, ISolution solution)
   {
      Lifetime = lifetime;
      _locks = locks;
      _solution = solution;
      // Not `new AllDocumentsAreCommittedReadConstraint(...)`: that class is internal from Rider 2026.3 on.
      _committed = solution.GetPsiServices().Files.AllDocumentsAreCommittedConstraint;
   }

   /// <summary>The call's lifetime: it ends once the call is answered, or has timed out, and stops the work still queued.</summary>
   public Lifetime Lifetime { get; }

   /// <remarks>
   ///   The callback may be retried when IDE writes interrupt it; it must have no side effects.
   /// </remarks>
   public Task<T> Read<T>(Func<T> read) =>
      _locks.StartConstrainedReadActionAsync(Lifetime,
                                             _committed,
                                             () =>
                                             {
                                                var result = read();
                                                Interruption.Current.CheckAndThrow();

                                                return result;
                                             });

   /// <summary>Runs a refactoring as Rider does, on its main thread under a read lock with every document committed.</summary>
   public Task<T> OnMainThread<T>(string tool, Func<T> work) =>
      _locks.ExecuteOrQueueReadLockAsync(Lifetime,
                                         $"DotNetAnalysisAndRefactoringMcp.{tool}",
                                         () =>
                                         {
                                            if(!Lifetime.IsAlive) throw new OperationCanceledException();
                                            _solution.GetPsiServices().Files.CommitAllDocuments();
                                            return work();
                                         });

   /// <remarks>
   ///   Prepare may be retried. The SDK reruns it if another write invalidates its main-thread continuation.
   ///   Only the continuation may modify the model.
   /// </remarks>
   public Task<T> ReadThenMain<T>(Func<ReadAndWriteScope, ReadAndWriteScope.ReadResult<T>> prepare) =>
      _locks.StartConstrainedReadAndMainThreadActionAsync(Lifetime,
                                                          _committed,
                                                          scope =>
                                                          {
                                                             var result = prepare(scope);
                                                             Interruption.Current.CheckAndThrow();

                                                             return result;
                                                          });
}
