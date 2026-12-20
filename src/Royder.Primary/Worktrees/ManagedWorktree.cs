using Compze.Threading.ResourceAccess;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;
using Compze.Threading.Tasks;

namespace Royder.Primary.Worktrees;

/// <summary>
///   One incarnation of a hosted worktree: its solution open in the private Rider, and the backend that serves it there.
///   Its calls hold leases until Rider has finished answering.
/// </summary>
sealed class ManagedWorktree(RegisteredWorktree registration, PendingWorktree opening, TimeProvider clock)
{
   /// <summary>
   ///   How long a call whose answer Royder lost may still run in Rider's backend: the tools answer every call within 120
   ///   seconds (<c>ToolCall.TimeoutSeconds</c>), and a margin.
   /// </summary>
   static readonly TimeSpan HowLongALostCallMayStillRun = TimeSpan.FromSeconds(130);

   /// <summary>How long its backend may take to say whether it still serves the solution, when asked after a failed call.</summary>
   static readonly TimeSpan HowLongItsBackendMayTakeToSay = TimeSpan.FromSeconds(5);

   readonly IThreadShared<Activity> _activity = IThreadShared.New(new Activity(clock.GetTimestamp()));
   readonly PendingWorktree _opening = opening;
   public RegisteredWorktree Registration { get; } = registration;
   public string SolutionPath => _opening.Solution;

   /// <summary>Rider's backend for its solution, the Royder server at the backend's own port: null until Rider has opened it.</summary>
   public RiderEndpoint? Backend => _activity.Locked(it => it.Backend);

   /// <summary>Records <paramref name="backend"/> as the one that serves its solution, once Rider has opened it.</summary>
   public void ServedBy(RiderEndpoint backend) => _activity.Locked(it => it.Backend = backend);

   /// <summary>
   ///   Its backend's row of its solution, as the backend's <c>/health</c> lists it: null while it has no backend, and
   ///   when the backend doesn't answer or lists no row of it.
   /// </summary>
   public async Task<JObject?> Health(CancellationToken cancel)
   {
      var health = Backend is { } backend ? await backend.Health(cancel).caf() : null;
      return (health?["solutions"] as JArray)?.OfType<JObject>().FirstOrDefault(it => RegisteredWorktree.SamePath((string?)it["path"], SolutionPath));
   }

   /// <summary>Whether its backend still answers, within a few seconds, with a row of its solution.</summary>
   public async Task<bool> StillServedByItsBackend()
   {
      using var within = new CancellationTokenSource(HowLongItsBackendMayTakeToSay);
      try { return await Health(within.Token).caf() != null; }
      catch(OperationCanceledException) when(within.IsCancellationRequested) { return false; }
      catch(HttpRequestException) { return false; } // It answered its health with an error.
   }

   /// <summary>
   ///   Whether the solution file was written, or deleted, since Rider had it open and ready. Rider's model of the solution
   ///   can't be trusted then, and the project is reopened.
   /// </summary>
   /// <remarks>
   ///   On 2026-11-24 the private Rider took in a project added to a worktree's <c>.slnx</c> by reloading the solution
   ///   with the projects the edit touched only, and dropped the other 28: their files were "in no project", and
   ///   <c>reload_projects</c> couldn't find them. In <c>verify_on_demand.py --check-solution-edit</c> it never took in
   ///   the new project. A desktop Rider took in the same kind of edit as it should.
   /// </remarks>
   /// <remarks>
   ///   The time is taken once the open is ready rather than as it begins, in case Rider writes the file as it opens it:
   ///   the project would be reopened again and again.
   /// </remarks>
   public bool SolutionFileChanged
   {
      get
      {
         var written = SolutionFileWritten();
         return _activity.Locked(it => it.Ready && written != it.SolutionFileWrittenWhenReady);
      }
   }

   /// <summary>
   ///   Whether its solution file no longer exists, as after a branch renamed or deleted it: the private Rider refuses to
   ///   save the project's private settings then, and its close discards them.
   /// </summary>
   public bool SolutionFileIsGone => !File.Exists(SolutionPath);

   /// <summary>
   ///   Whether Rider's caches of the solution are corrupted, as its health said (<c>cachesCorrupted</c>): Rider stores
   ///   nothing it learns of the code any more, and its answers go out of date. Closing the project deletes the caches,
   ///   and the project is opened again with new ones.
   /// </summary>
   /// <remarks>
   ///   On 2026-11-28 the caches of two ClaudeTooling worktrees failed within three minutes of opening. In one of them
   ///   <c>inspect_code</c> answered errors from a moment when a file was half written for half an hour, while the build
   ///   and the live daemon found none: solution-wide analysis no longer re-analyzed the files that use a declaration
   ///   that changed.
   /// </remarks>
   public bool CachesCorrupted => _activity.Locked(it => it.CachesCorrupted);

   public void MarkCachesCorrupted() => _activity.Locked(it => it.CachesCorrupted = true);

   /// <summary>Whether Rider's model of the solution can't be trusted any more, and the project is to be opened again.</summary>
   public bool NeedsReopening => SolutionFileChanged || CachesCorrupted;

   public bool Ready => _activity.Locked(it => it.Ready);
   public TimeSpan IdleFor => _activity.Locked(it => clock.GetElapsedTime(it.LastUse));

   /// <summary>Whether it can be closed now: no call holds it, and none whose answer Royder lost may still run in Rider.</summary>
   public bool Idle => _activity.Locked(it => it.WhyItCannotClose(clock.GetUtcNow()) == null);

   /// <summary>Warm-ups, failed closes pending cleanup and calls still taking their first leases cannot make room.</summary>
   public bool CanMakeRoom => _activity.Locked(CanCloseForCapacity);

   bool CanCloseForCapacity(Activity activity) =>
      activity.Ready && !_opening.HasWaitingCalls && activity.WhyItCannotClose(clock.GetUtcNow()) == null;

   public void MarkReady()
   {
      var written = SolutionFileWritten();
      _activity.Locked(it =>
      {
         if(it.Backend == null) throw new InvalidOperationException($"'{SolutionPath}' was marked ready before Rider's backend for it was known.");
         it.Ready = true;
         it.LastUse = clock.GetTimestamp();
         it.SolutionFileWrittenWhenReady = written;
      });
   }

   DateTime? SolutionFileWritten() => File.Exists(SolutionPath) ? File.GetLastWriteTimeUtc(SolutionPath) : null;

   /// <summary>Begins its close, taking it out of use; throws, saying why, while it can't be closed (<see cref="Idle"/>).</summary>
   public void BeginClose() => _activity.Locked(it =>
   {
      if(it.WhyItCannotClose(clock.GetUtcNow()) is { } why) throw new InvalidOperationException($"'{SolutionPath}' {why}.");
      it.BeginClose();
   });

   /// <summary>A call may have taken a lease since the idle worktrees were ranked. Skip this one if it did.</summary>
   public bool TryBeginIdleClose() => _activity.Locked(it =>
   {
      if(!CanCloseForCapacity(it)) return false;
      it.BeginClose();
      return true;
   });

   /// <summary>When maintenance should try again. An explicit close can always retry immediately.</summary>
   public CloseFailure? LastCloseFailure => _activity.Locked(it => it.LastCloseFailure);

   /// <summary>A partially closed project stays out of use until a later cleanup confirms closure.</summary>
   public void RetryCloseLater(string reason) => _activity.Locked(it =>
   {
      it.Closing = false;
      it.LastCloseFailure = CloseFailure.After(it.LastCloseFailure, reason, clock.GetUtcNow());
   });

   /// <summary>A failed close delays the next automatic attempt, doubling the wait up to five minutes.</summary>
   public sealed record CloseFailure(string Reason, DateTimeOffset RetryAt, TimeSpan Delay)
   {
      public static CloseFailure After(CloseFailure? previous, string reason, DateTimeOffset now)
      {
         var delay = TimeSpan.FromSeconds(previous == null ? 15 : Math.Min(previous.Delay.TotalSeconds * 2, 300));
         return new CloseFailure(reason, now + delay, delay);
      }
   }

   /// <summary>
   ///   Takes it out of use for good, as the private Rider it was open in has been ended: the maintenance closes it once no
   ///   call holds it, which has nothing left to close in Rider, and the worktree's next call opens it again.
   /// </summary>
   public void EndedWithItsRider() => TakeOutOfUse();

   /// <summary>Its next call opens it again, once it has been closed.</summary>
   void TakeOutOfUse() => _activity.Locked(it => it.Ready = false);

   public Lease? TryUse() => _activity.Locked(it =>
   {
      if(!it.Ready) return null;
      it.Calls++;
      return new Lease(this);
   });

   sealed class Activity(long lastUse)
   {
      public long LastUse = lastUse;
      public int Calls;
      public bool Ready;
      public bool Closing;
      public CloseFailure? LastCloseFailure;
      public bool CachesCorrupted;
      public DateTime? SolutionFileWrittenWhenReady;
      public RiderEndpoint? Backend;

      /// <summary>Of the calls whose answers Royder lost, the one that may run in Rider the longest.</summary>
      public LostCall? Lost;

      public void BeginClose()
      {
         Ready = false;
         Closing = true;
      }

      /// <summary>Why it can't be closed <paramref name="now"/>, said as what follows its solution's path: null when it can.</summary>
      public string? WhyItCannotClose(DateTimeOffset now) =>
         Calls > 0 ? $"has {Calls} call{(Calls == 1 ? "" : "s")} in flight in Rider"
         : Closing ? "is closing already"
         : Lost is { } lost && now < lost.MayRunUntil ? lost.WhyItCannotClose
         : null;
   }

   /// <summary>
   ///   A call whose answer Royder lost while it ran in the backend, its connection cut or not answered in time: which
   ///   tool's, when, and until when it may still run there.
   /// </summary>
   sealed record LostCall(string Tool, DateTimeOffset At, DateTimeOffset MayRunUntil)
   {
      public string WhyItCannotClose =>
         $"may still be running {Tool} in Rider, a call whose answer Royder lost at {At.ToLocalTime():HH:mm:ss}: "
       + $"it can be closed, and opened again, from {MayRunUntil.ToLocalTime():HH:mm:ss}, so send the call again then";
   }

   /// <summary>
   ///   Records that Royder lost the answer to <paramref name="tool"/>'s call while it may still run in the backend, and
   ///   takes it out of use unless the backend still serves it. The time until which the call may run.
   /// </summary>
   DateTimeOffset LostTheAnswerToACall(string tool, bool backendStillServes) => _activity.Locked(it =>
   {
      var now = clock.GetUtcNow();
      var until = now + HowLongALostCallMayStillRun;
      if(it.Lost == null || it.Lost.MayRunUntil < until) it.Lost = new LostCall(tool, now, until);
      if(!backendStillServes) it.Ready = false;
      return until;
   });

   /// <summary>A call's hold on the worktree, from before it is sent to Rider until Rider has answered it, or can't any more.</summary>
   public sealed class Lease(ManagedWorktree worktree) : IDisposable
   {
      /// <summary>The backend that answers the worktree's calls: a lease is given only once Rider has opened it.</summary>
      public RiderEndpoint Backend => worktree.Backend ?? throw new InvalidOperationException($"'{worktree.SolutionPath}' is in use with no backend.");

      /// <inheritdoc cref="ManagedWorktree.StillServedByItsBackend"/>
      public Task<bool> StillServedByItsBackend() => worktree.StillServedByItsBackend();

      /// <summary>
      ///   Royder lost the answer to the call to <paramref name="tool"/> while it may still run in the backend, its
      ///   connection cut or the answer not in time: the worktree isn't closed until the call can't be running, a little
      ///   over two minutes, and stays in use if its backend still serves it, <paramref name="backendStillServes"/>.
      ///   Otherwise it opens again at its next call after then. The time until which the call may run.
      /// </summary>
      /// <remarks>
      ///   Until 2026-12-07 every such worktree was taken out of use: when another worktree's backend closed while relaying
      ///   the call, Royder refused every call for the worktree for 130 seconds, saying it "has active calls or is closing",
      ///   and then opened it again, cold, though its own backend had answered all along.
      /// </remarks>
      public DateTimeOffset LostTheAnswerToTheCall(string tool, bool backendStillServes) => worktree.LostTheAnswerToACall(tool, backendStillServes);

      /// <summary>
      ///   Its backend no longer serves the worktree, and nothing sent to it can still be running there: the worktree is
      ///   taken out of use, and opens again at its next call.
      /// </summary>
      public void BackendNoLongerServes() => worktree.TakeOutOfUse();

      public void Dispose() => worktree.FinishedCall();
   }

   void FinishedCall() => _activity.Locked(it =>
   {
      it.LastUse = clock.GetTimestamp();
      it.Calls--;
   });
}
