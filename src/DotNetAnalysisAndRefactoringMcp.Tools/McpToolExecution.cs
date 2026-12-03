using System;
using System.Diagnostics;
using System.Threading.Tasks;
using JetBrains.Application;
using JetBrains.Application.Threading;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   One tool call's execution: interruptible PSI reads and optional main-thread continuations against committed
///   documents, for as long as the call lives, and how long ago the call began.
/// </summary>
public sealed class McpToolExecution
{
   readonly Lifetime _lifetime;
   readonly IShellLocks _locks;
   readonly IReadConstraint _committed;
   readonly ISolution _solution;
   readonly Stopwatch _sinceTheCallBegan = Stopwatch.StartNew();

   /// <remarks>Created as the tools take up the call, before its disk sync: <see cref="SinceTheCallBegan"/> counts from then.</remarks>
   public McpToolExecution(Lifetime lifetime, IShellLocks locks, ISolution solution)
   {
      _lifetime = lifetime;
      _locks = locks;
      _solution = solution;
      // Not `new AllDocumentsAreCommittedReadConstraint(...)`: that class is internal from Rider 2026.3 on.
      _committed = solution.GetPsiServices().Files.AllDocumentsAreCommittedConstraint;
   }

   /// <summary>
   ///   How long ago the tools took up the call. Not counted: the time the call spent on its way to them, such as the
   ///   standalone primary's opening its solution first.
   /// </summary>
   /// <remarks>
   ///   refactor: the call's <see cref="ToolCallRecords.ToolCallRecord"/> times the call too, from a moment before this
   ///   execution is created, with a clock of its own. One clock of the call should serve both: such as this one, given
   ///   the record's, which <c>ToolCall</c> would pass it.
   /// </remarks>
   public TimeSpan SinceTheCallBegan => _sinceTheCallBegan.Elapsed;

   /// <remarks>
   ///   The callback may be retried when IDE writes interrupt it; it must have no side effects.
   /// </remarks>
   public Task<T> Read<T>(Func<T> read) =>
      _locks.StartConstrainedReadActionAsync(_lifetime,
                                             _committed,
                                             () =>
                                             {
                                                var result = read();
                                                Interruption.Current.CheckAndThrow();

                                                return result;
                                             });

   /// <summary>Runs a refactoring as Rider does, on its main thread under a read lock with every document committed.</summary>
   public Task<T> OnMainThread<T>(string tool, Func<T> work) =>
      _locks.ExecuteOrQueueReadLockAsync(_lifetime,
                                         $"DotNetAnalysisAndRefactoringMcp.{tool}",
                                         () =>
                                         {
                                            if(!_lifetime.IsAlive) throw new OperationCanceledException();
                                            _solution.GetPsiServices().Files.CommitAllDocuments();
                                            return work();
                                         });

   /// <remarks>
   ///   Prepare may be retried. The SDK reruns it if another write invalidates its main-thread continuation.
   ///   Only the continuation may modify the model.
   /// </remarks>
   public Task<T> ReadThenMain<T>(Func<ReadAndWriteScope, ReadAndWriteScope.ReadResult<T>> prepare) =>
      _locks.StartConstrainedReadAndMainThreadActionAsync(_lifetime,
                                                          _committed,
                                                          scope =>
                                                          {
                                                             var result = prepare(scope);
                                                             Interruption.Current.CheckAndThrow();

                                                             return result;
                                                          });
}
