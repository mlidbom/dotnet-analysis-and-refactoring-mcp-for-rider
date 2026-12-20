using Compze.Threading.Tasks;
using Royder.Primary.Transport;

namespace Royder.Primary.Worktrees;

#pragma warning disable CA1001 //review: _closed needs no disposal: it has no timer and no wait handle, and the linked sources registered on its token are disposed of by their owners. Disposing of it as the warm-up ends would race the Cancel of a caller that found it in ManagedWorktrees' _starting a moment before, and Cancel throws on a disposed source.
/// <summary>A shared warm-up. Cancelling an individual tool call stops its wait; closing its project cancels the warm-up.</summary>
sealed class PendingWorktree
#pragma warning restore CA1001
{
   readonly CancellationTokenSource _closed = new();
   readonly Lazy<Task<ManagedWorktree>> _ready;
   bool _closedItsProject;
   int _waitingCalls;

   public string Solution { get; }

   /// <summary>How far it has come, for a call that comes before it is done.</summary>
   public WarmUp WarmUp { get; }

   /// <param name="solution">The solution it opens.</param>
   /// <param name="clock">What its <see cref="WarmUp"/> times it by.</param>
   /// <param name="start">Starts it, given itself and the token its <see cref="Cancel"/> cancels: at the first <see cref="Ready"/>.</param>
   public PendingWorktree(string solution, TimeProvider clock, Func<PendingWorktree, CancellationToken, Task<ManagedWorktree>> start)
   {
      Solution = solution;
      WarmUp = new WarmUp(clock);
      _ready = new(() => start(this, _closed.Token));
   }

   Task<ManagedWorktree> Ready => _ready.Value;

   /// <summary>A newly ready worktree is still in use until its waiting callers have taken their leases.</summary>
   public bool HasWaitingCalls => Volatile.Read(ref _waitingCalls) != 0;

   public async Task<ManagedWorktree.Lease> AcquireLease(TrustedRepositories trusted, AnswerDeadline deadline, CancellationToken wait)
   {
      Interlocked.Increment(ref _waitingCalls);
      try
      {
         var ready = Ready;
         ManagedWorktree opened;
         try { opened = await deadline.Awaited(ready, wait).caf(); }
         catch(TimeoutException) when(!ready.IsCompleted)
         {
            throw new InvalidOperationException($"'{Solution}' is still opening, which takes about a minute from a cold start: {WarmUp}. Only the warm-up continues: retry the tool call in half a minute.");
         }
         if(RegisteredWorktree.Find(opened.Registration.Root, trusted) != opened.Registration)
            throw new InvalidOperationException("The worktree changed during startup.");
         return opened.TryUse() ?? throw new InvalidOperationException("This worktree is closing.");
      }
      finally { Interlocked.Decrement(ref _waitingCalls); }
   }

   /// <summary>
   ///   Waits for this warm-up and its cleanup, including closing its project and updating the journal after
   ///   cancellation. The call awaiting <see cref="Ready"/> receives the warm-up's outcome.
   /// </summary>
   public async Task WaitUntilFinished() => await ((Task)Ready).caf(ConfigureAwaitOptions.SuppressThrowing);

   public void Cancel() => _closed.Cancel();

   /// <summary>Records that its cleanup closed the project it had opened in the private Rider, as it failed or was cancelled.</summary>
   public void ClosedTheProjectItOpened() => _closedItsProject = true;

   /// <summary>
   ///   Cancels it, as a close of its worktree does, and waits until it has finished, its cleanup included: whether its
   ///   cleanup closed a project it had opened in the private Rider.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-10 a close cancelled it and then looked for a project open: when the cleanup had closed it first,
   ///   <c>close_worktree</c> answered "Nothing to close", though it had closed the project.
   /// </remarks>
   public async Task<bool> CancelledForAClose(CancellationToken wait)
   {
      Cancel();
      await WaitUntilFinished().WaitAsync(wait).caf();
      return _closedItsProject;
   }
}
