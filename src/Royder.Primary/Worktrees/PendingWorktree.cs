using Compze.Threading.Tasks;

namespace Royder.Primary.Worktrees;

#pragma warning disable CA1001 //review: _closed needs no disposal: it has no timer and no wait handle, and the linked sources registered on its token are disposed of by their owners. Disposing of it as the warm-up ends would race the Cancel of a caller that found it in ManagedWorktrees' _starting a moment before, and Cancel throws on a disposed source.
/// <summary>A shared warm-up. Cancelling an individual tool call stops its wait; closing its project cancels the warm-up.</summary>
sealed class PendingWorktree
#pragma warning restore CA1001
{
   readonly CancellationTokenSource _closed = new();
   readonly Lazy<Task<ManagedWorktree>> _ready;

   public string Solution { get; }

   /// <summary>How far it has come, for a call that comes before it is done.</summary>
   public WarmUp WarmUp { get; }

   public PendingWorktree(string solution, TimeProvider clock, Func<WarmUp, CancellationToken, Task<ManagedWorktree>> start)
   {
      Solution = solution;
      WarmUp = new WarmUp(clock);
      _ready = new(() => start(WarmUp, _closed.Token));
   }

   public Task<ManagedWorktree> Ready => _ready.Value;

   /// <summary>
   ///   Waits for this warm-up and its cleanup, including closing its project and updating the journal after
   ///   cancellation. The call awaiting <see cref="Ready"/> receives the warm-up's outcome.
   /// </summary>
   public async Task WaitUntilFinished() => await ((Task)Ready).caf(ConfigureAwaitOptions.SuppressThrowing);

   public void Cancel() => _closed.Cancel();
}
