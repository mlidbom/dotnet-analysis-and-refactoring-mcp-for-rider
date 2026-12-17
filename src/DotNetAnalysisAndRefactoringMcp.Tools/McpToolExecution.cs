using System;
using System.Threading;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Threading;
using DotNetAnalysisAndRefactoringMcp.ToolCallRecords;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.Application;
using JetBrains.Application.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Transactions;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   One tool call's execution: interruptible PSI reads, and work on Rider's main thread against committed documents,
///   for as long as the call lives; and whether that work has begun.
/// </summary>
/// <remarks>
///   Whether the work has begun on the main thread tells whether an edit can still be cancelled. Until it begins, ending
///   the call's lifetime keeps it from ever beginning. Once it has, nothing in Royder stops it: ReSharper's refactorings
///   don't stop for a lifetime, and on 2026-12-02 one hung four minutes on Rider's main thread, waiting for Rider's
///   frontend, long after its call had timed out (see <see cref="Tools.EditCall"/>).
/// </remarks>
public sealed class McpToolExecution
{
   readonly IShellLocks _locks;
   readonly IReadConstraint _committed;
   readonly ISolution _solution;
   readonly TimeSpan _holdTheMainThread;
   readonly CallersDeadline _deadline;
   readonly ToolCallRecord _call;

   /// <summary>
   ///   Whether the call's work has begun on Rider's main thread, or was cancelled before it began: whichever comes first,
   ///   on their two threads, decides for good.
   /// </summary>
   readonly IThreadShared<WorkOnTheMainThread> _work = ThreadShared.New(new WorkOnTheMainThread());

   /// <summary>
   ///   The execution of a call to a tool in <paramref name="solution"/>, for as long as <paramref name="lifetime"/> lives.
   ///   A specification's <paramref name="faults"/> can hold the main thread or rescan answers. Its caller gives up at
   ///   <paramref name="deadline"/>, counted by the clock of the <paramref name="call"/>'s record.
   /// </summary>
   internal McpToolExecution(Lifetime lifetime, IShellLocks locks, ISolution solution, FaultsForSpecifications faults, CallersDeadline deadline, ToolCallRecord call)
   {
      Lifetime = lifetime;
      _locks = locks;
      _solution = solution;
      _holdTheMainThread = faults.HoldTheMainThread;
      Rescans = new Rescans(solution, locks, lifetime, faults.HoldRescanAnswers);
      _deadline = deadline;
      _call = call;
      // Not `new AllDocumentsAreCommittedReadConstraint(...)`: that class is internal from Rider 2026.3 on.
      _committed = solution.GetPsiServices().Files.AllDocumentsAreCommittedConstraint;
   }

   /// <summary>The call's lifetime: it ends once the call is answered, or has timed out, and stops the work still queued.</summary>
   public Lifetime Lifetime { get; }

   /// <summary>This call's requests to Rider's frontend, including the disk sync's and any retries before an edit.</summary>
   internal Rescans Rescans { get; }

   /// <summary>
   ///   How long the caller still waits for the answer (<see cref="CallersDeadline"/>): work that would go on longer, such
   ///   as an inspection of many files, stops before then and answers what it has.
   /// </summary>
   public TimeSpan LeftOfTheCallersDeadline => _deadline.Within - _call.SinceItBegan;

   /// <summary>
   ///   Makes sure the call's work never begins on Rider's main thread, unless it already has. Whether it never will:
   ///   false once it has begun. The caller ends the call's lifetime, which stops what the call still waits for.
   /// </summary>
   public bool CancelUnlessBegunOnTheMainThread() =>
      _work.Locked(it =>
      {
         it.CancelledBeforeItBegan = !it.Begun;
         return it.CancelledBeforeItBegan;
      });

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
                                            BeginOnTheMainThread();
                                            _solution.GetPsiServices().Files.CommitAllDocuments();
                                            return work();
                                         });

   /// <summary>
   ///   Runs a write tool's work on Rider's main thread under the write lock, with every document committed: in a PSI
   ///   transaction that commits as it ends, unless <paramref name="inItsOwnTransactions"/>, for work that opens its own,
   ///   such as ReSharper's code cleanup.
   /// </summary>
   public Task<T> UnderTheWriteLock<T>(string tool, bool inItsOwnTransactions, Func<T> work) =>
      _locks.ExecuteOrQueueReadLockAsync(Lifetime,
                                         $"DotNetAnalysisAndRefactoringMcp.{tool}",
                                         () =>
                                         {
                                            var result = default(T);
                                            _locks.ExecuteWithWriteLock(() =>
                                            {
                                               BeginOnTheMainThread();
                                               var psiServices = _solution.GetPsiServices();
                                               psiServices.Files.CommitAllDocuments();
                                               if(inItsOwnTransactions)
                                               {
                                                  result = work();
                                                  return;
                                               }

                                               using var transaction = PsiTransactionCookie.CreateAutoCommitCookieWithCachesUpdate(psiServices, $"DotNetAnalysisAndRefactoringMcp.{tool}");
                                               result = work();
                                            });

                                            return result;
                                         });

   /// <remarks>
   ///   Prepare may be retried. The SDK reruns it if another write invalidates its main-thread continuation.
   ///   Only the continuation may modify the model: <see cref="ThenOnMainThread"/>.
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

   /// <summary>
   ///   The continuation of a <see cref="ReadThenMain{T}"/>'s preparation, in <paramref name="scope"/>: <paramref name="work"/>,
   ///   which runs on Rider's main thread once the preparation is done, unless the call was cancelled before.
   /// </summary>
   public ReadAndWriteScope.ReadResult<T> ThenOnMainThread<T>(ReadAndWriteScope scope, Func<T> work) =>
      scope.MainReadAction(() =>
      {
         BeginOnTheMainThread();
         return work();
      });

   /// <summary>
   ///   Marks the call's work begun on Rider's main thread, as it begins there, unless it was cancelled before: then it
   ///   never begins.
   /// </summary>
   void BeginOnTheMainThread()
   {
      if(!Lifetime.IsAlive || !_work.Locked(it => it.Begun = !it.CancelledBeforeItBegan))
         throw new OperationCanceledException();
      if(_holdTheMainThread > TimeSpan.Zero)
         Thread.Sleep(_holdTheMainThread);
   }

   /// <summary>What <see cref="_work"/> holds: set by the work's beginning, or by its cancellation, whichever comes first.</summary>
   sealed class WorkOnTheMainThread
   {
      public bool Begun;
      public bool CancelledBeforeItBegan;
   }
}
