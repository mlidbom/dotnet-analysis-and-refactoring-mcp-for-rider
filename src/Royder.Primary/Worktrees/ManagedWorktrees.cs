using System.Collections.Concurrent;
using Newtonsoft.Json.Linq;
using Royder.Primary.Hosting;
using Royder.Primary.Transport;
using Compze.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Serving.Routing;

namespace Royder.Primary.Worktrees;

/// <summary>Owns the worktrees in one private Rider JVM, from opening a project to releasing the last worker.</summary>
sealed class ManagedWorktrees(PrimarySettings settings, IPrivateRider host, PrivateRiderBasePort basePort, RiderReadiness readiness,
                             OrdinaryRiders ordinary, WorktreeJournal journal, PreviousPrimary predecessor, TimeProvider clock,
                             IHostApplicationLifetime lifetime, ILogger<ManagedWorktrees> log) : BackgroundService
{
   readonly ConcurrentDictionary<string, ManagedWorktree> _open = new(StringComparer.OrdinalIgnoreCase);
   readonly ConcurrentDictionary<RegisteredWorktree, PendingWorktree> _starting = new();
   readonly SemaphoreSlim _changes = new(1);
   int _requestsToEndThePrivateRider;
   public ManagedWorktree[] Open => [.._open.Values.Where(it => it.Ready)];
   public string[] Opening => [.._starting.Keys.Select(it => it.Root)];

   public RegisteredWorktree? Registration(string path) => RegisteredWorktree.Find(path, settings.Trusted);

   public override async Task StartAsync(CancellationToken cancel)
   {
      await journal.Recover(host, settings, cancel).caf();
      await base.StartAsync(cancel).caf();
   }

   /// <summary>How long Rider may take to open a solution, once no other worktree's open or close is in the way.</summary>
   static readonly TimeSpan HowLongOpeningMayTake = TimeSpan.FromMinutes(4);

   /// <summary>
   ///   How long Rider may take, once it has a solution open, to load its projects, index it and run its source
   ///   generators, before the warm-up fails and its project is closed.
   /// </summary>
   /// <remarks>
   ///   Until 2026-11-24 the four minutes of <see cref="HowLongOpeningMayTake"/> covered this too, counted from the call
   ///   that started the warm-up, the time queued behind other worktrees included. A build in a Compze worktree made the
   ///   private Rider reload all 117 of its projects in the middle of the warm-up, and its source generators waited for
   ///   that: the warm-up failed twice, each next call started over from a cold open, and an agent was told "still
   ///   opening" for 20 minutes. The open that the build left alone was ready in 2 minutes.
   /// </remarks>
   static readonly TimeSpan HowLongWarmingUpMayTake = TimeSpan.FromMinutes(15);

   /// <summary>
   ///   The solution of <paramref name="worktree"/> that the private Rider is opening, or else has open: null when it has
   ///   neither.
   /// </summary>
   public OpenOrOpeningSolution? OpenOrOpeningSolutionOf(RegisteredWorktree worktree) =>
      _starting.TryGetValue(worktree, out var starting) ? new OpenOrOpeningSolution(starting.Solution, Opening: true)
      : _open.TryGetValue(worktree.Root, out var open) && open.Registration == worktree ? new OpenOrOpeningSolution(open.SolutionPath, Opening: false)
      : null;

   /// <summary>
   ///   The solution of <paramref name="worktree"/> that a call for <paramref name="absolutePaths"/> goes to: the
   ///   <paramref name="explicitSolution"/> it names, if any; else the one open or opening, when it lists the projects of
   ///   the paths; else the one that fits them best (<see cref="RegisteredWorktree.SolutionFor"/>).
   /// </summary>
   /// <remarks>
   ///   The one open or opening comes first, before the one the repository names and the ranking of
   ///   <see cref="SolutionFit"/>: a call for another solution is refused while the worktree has one open or opening
   ///   (<see cref="OpenOrOpeningSolution"/>). On 2026-12-09 a call for a file of a cfproj, while its worktree's
   ///   <c>ClaudeTooling.slnx</c> was opening, chose the cfproj's own solution, whose folder holds the file more closely.
   /// </remarks>
   public async Task<string> SolutionFor(RegisteredWorktree worktree, IReadOnlyList<string> absolutePaths, string? explicitSolution, CancellationToken cancel) =>
      explicitSolution == null && OpenOrOpeningSolutionOf(worktree) is { } served && File.Exists(served.Path)
      && new PathsToRoute(absolutePaths).AreTheirProjectsListedBy(SolutionFile.Read(served.Path))
         ? served.Path
         : await worktree.SolutionFor(absolutePaths, explicitSolution, cancel).caf();

   /// <summary>
   ///   A lease of <paramref name="solution"/> of <paramref name="registration"/> open in the private Rider, opened for it
   ///   unless it is: refused while the worktree has another solution open or opening (<see cref="OpenOrOpeningSolution"/>).
   /// </summary>
   public async Task<ManagedWorktree.Lease> Use(RegisteredWorktree registration, string solution, AnswerDeadline deadline, CancellationToken wait)
   {
      if(Volatile.Read(ref _requestsToEndThePrivateRider) != 0)
         throw new InvalidOperationException("Royder is ending its private Rider. Nothing was sent. Retry once it has ended.");
      if(OpenOrOpeningSolutionOf(registration) is { } served && !RegisteredWorktree.SamePath(served.Path, solution)) throw served.RefusalOf(solution);
      if(_open.TryGetValue(registration.Root, out var existing) && existing.Registration == registration &&
         !existing.NeedsReopening && existing.TryUse() is { } lease) return lease;
      var start = _starting.GetOrAdd(registration, _ => new PendingWorktree(solution, clock, (pending, cancel) => Start(registration, pending, cancel)));
      // Another call may have begun opening another solution since.
      if(!RegisteredWorktree.SamePath(start.Solution, solution)) throw new OpenOrOpeningSolution(start.Solution, Opening: true).RefusalOf(solution);
      return await start.AcquireLease(settings.Trusted, deadline, wait).caf();
   }

   async Task<ManagedWorktree> Start(RegisteredWorktree registration, PendingWorktree pending, CancellationToken stop)
   {
      using var stopping = CancellationTokenSource.CreateLinkedTokenSource(stop, lifetime.ApplicationStopping);
      try
      {
         return await OpenProject(registration, pending, stopping.Token).caf();
      }
      catch(Exception ex) { log.LogWarning("Opening {Solution}, {WarmUp}: {Reason}", pending.Solution, pending.WarmUp, ex.Message); throw; }
      finally { _starting.TryRemove(registration, out _); }
   }

   async Task<ManagedWorktree> OpenProject(RegisteredWorktree registration, PendingWorktree pending, CancellationToken cancel)
   {
      var (solution, warmUp) = (pending.Solution, pending.WarmUp);
      ManagedWorktree? opened = null;
      try
      {
         ManagedWorktree project;
         if(!predecessor.HasStopped)
         {
            warmUp.WaitsFor("the primary that handed this one the port to close its projects and stop its private Rider");
            await predecessor.Stopped(cancel).caf();
         }
         RejectIfAllInUse(registration);
         await _changes.WaitAsync(cancel).caf();
         try
         {
            if(Registration(registration.Root) != registration) throw new InvalidOperationException("The requested Git registration changed.");
            _open.TryGetValue(registration.Root, out var existing);
            // Use refuses another solution before it starts an open, but outside this lock: another call's open can come between.
            if(existing != null && existing.Registration == registration && !RegisteredWorktree.SamePath(existing.SolutionPath, solution))
               throw new OpenOrOpeningSolution(existing.SolutionPath, Opening: false).RefusalOf(solution);
            if(existing != null && existing.Registration == registration && existing.Ready && !existing.NeedsReopening) return existing;
            warmUp.WaitsFor("Rider to open the solution");
            project = await Within(HowLongOpeningMayTake, "Opening the solution in Rider", async opening =>
            {
               if(existing != null) await Close(existing, existing.Registration != registration, opening).caf();
               await RequireNoOrdinaryRider(registration, opening).caf();
               await basePort.Held(warmUp.WaitsFor, opening).caf();
               await MakeRoom(pending, opening).caf();
               if(basePort.GetBackendPortError() is { } error) throw NoCapacity(error, _open.Values);
               warmUp.WaitsFor("Rider to open the solution");
               opening.ThrowIfCancellationRequested();
               opened = new ManagedWorktree(registration, pending, clock);
               journal.Opening(registration, solution);
               _open[registration.Root] = opened;
               opened.ServedBy(await host.OpenAsync(registration, solution, warmUp.WaitsFor, opening).caf());
               return opened;
            }, cancel).caf();
         }
         finally { _changes.Release(); }

         return await Within(HowLongWarmingUpMayTake, "Loading, indexing and generating the solution's sources in Rider", async warming =>
         {
            await readiness.Wait(project, warmUp, warming).caf();
            await _changes.WaitAsync(warming).caf();
            try
            {
               if(!_open.TryGetValue(registration.Root, out var current) || current != project || Registration(registration.Root) != registration)
                  throw new InvalidOperationException("The worktree changed during startup.");
               await RequireNoOrdinaryRider(registration, warming).caf();
               project.MarkReady();
               return project;
            }
            finally { _changes.Release(); }
         }, cancel).caf();
      }
      catch(Exception openingFailure)
      {
         if(opened != null)
         {
            await _changes.WaitAsync(CancellationToken.None).caf(); // The cleanup must run, even when the warm-up was cancelled.
            try
            {
               if(_open.TryGetValue(registration.Root, out var same) && same == opened)
               {
                  await Close(opened, Registration(registration.Root) != registration, CancellationToken.None).caf();
                  pending.ClosedTheProjectItOpened();
               }
            }
            catch(Exception closeFailure) { throw new AggregateException("The project failed to open and cleanup also failed.", openingFailure, closeFailure); }
            finally { _changes.Release(); }
         }
         throw;
      }
   }

   /// <summary>When the last slot is still opening, reject a new worktree without queuing behind that open.</summary>
   void RejectIfAllInUse(RegisteredWorktree registration)
   {
      var occupied = _open.Values;
      if(occupied.Count >= settings.MaxPrivateWorktrees &&
         !occupied.Any(it => RegisteredWorktree.SamePath(it.Registration.Root, registration.Root) || it.CanMakeRoom))
         throw WorktreeLimitReached(occupied);
   }

   /// <summary>
   ///   Recheck under the same lock as the open. Each admitted worktree counts from before
   ///   <see cref="IPrivateRider.OpenAsync"/> until its close succeeds, including while indexing.
   /// </summary>
   async Task MakeRoom(PendingWorktree pending, CancellationToken cancel)
   {
      var occupied = _open.Values;
      if(occupied.Count < settings.MaxPrivateWorktrees) return;
      foreach(var worktree in occupied.Where(it => it.CanMakeRoom).OrderByDescending(it => it.IdleFor))
      {
         var discard = Registration(worktree.Registration.Root) != worktree.Registration;
         cancel.ThrowIfCancellationRequested();
         if(!worktree.TryBeginIdleClose()) continue;
         pending.WarmUp.WaitsFor($"Rider to close {worktree.SolutionPath} to make room");
         log.LogInformation("Closing {Solution}, idle for {Seconds:0.0} seconds, to open {Requested}. The private Rider reached its limit of {Limit} worktrees.",
                            worktree.SolutionPath, worktree.IdleFor.TotalSeconds, pending.Solution, settings.MaxPrivateWorktrees);
         await FinishClose(worktree, discard, cancel).caf();
         return;
      }
      throw WorktreeLimitReached(occupied);
   }

   InvalidOperationException WorktreeLimitReached(ICollection<ManagedWorktree> occupied)
   {
      var limit = settings.MaxPrivateWorktrees;
      var worktrees = limit == 1 ? "worktree" : "worktrees";
      var reason = occupied.Any(it => it.LastCloseFailure != null) ? "cleanup is pending after a failed close"
                 : limit == 1 ? "it is in use" : "all are in use";
      return NoCapacity($"The private Rider serves at most {limit} {worktrees} at a time and {reason}.", occupied);
   }

   static InvalidOperationException NoCapacity(string reason, ICollection<ManagedWorktree> occupied) =>
      new(occupied.Count == 0 ? $"{reason} Retry in a minute."
         : $"{reason} Retry in a minute or use close_worktree on a worktree you own.\n" +
           string.Join('\n', occupied.Select(it => it.SolutionPath).Order(StringComparer.OrdinalIgnoreCase)));

   /// <summary>
   ///   The result of <paramref name="step"/>, a step of a warm-up, which is given up with a <see cref="TimeoutException"/>
   ///   naming it, <paramref name="what"/>, once it has taken <paramref name="limit"/>.
   /// </summary>
   static async Task<T> Within<T>(TimeSpan limit, string what, Func<CancellationToken, Task<T>> step, CancellationToken cancel)
   {
      using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
      deadline.CancelAfter(limit);
      try { return await step(deadline.Token).caf(); }
      catch(OperationCanceledException) when(deadline.IsCancellationRequested && !cancel.IsCancellationRequested)
      {
         throw new TimeoutException($"{what} took longer than {limit.TotalMinutes} minutes.");
      }
   }

   async Task RequireNoOrdinaryRider(RegisteredWorktree tree, CancellationToken cancel)
   {
      if((await ordinary.Solutions(cancel).caf()).Any(it => RegisteredWorktree.SamePath(it.WorkTree, tree.Root)))
         throw new InvalidOperationException($"An ordinary Rider has worktree '{tree.Root}' open.");
   }

   /// <summary>
   ///   Closes the project open for <paramref name="solutionPath"/> in a worktree Git no longer lists, such as one
   ///   <c>git worktree remove</c> unregistered while Rider's backend held its folder. Whether it closed one, a start's
   ///   included (<see cref="PendingWorktree.CancelledForAClose"/>).
   /// </summary>
   /// <remarks>
   ///   The maintenance loop closes such a project by itself once it is idle, and a call that comes while it does waits
   ///   for it here. Until 2026-11-24 <c>close_worktree</c> refused the solution, as in no trusted checkout, and the hub's
   ///   cleanup of the folder had nothing to ask Royder.
   /// </remarks>
   public async Task<bool> CloseUnregistered(string solutionPath, CancellationToken cancel)
   {
      var closedAsTheirStartsEnded = await Task.WhenAll(_starting.Values.Where(it => RegisteredWorktree.SamePath(it.Solution, solutionPath))
                                                                 .Select(it => it.CancelledForAClose(cancel))).caf();
      await _changes.WaitAsync(cancel).caf();
      try
      {
         var opened = _open.Values.FirstOrDefault(it => RegisteredWorktree.SamePath(it.SolutionPath, solutionPath));
         if(opened != null) await Close(opened, true, cancel).caf();
         return opened != null || closedAsTheirStartsEnded.Contains(true);
      }
      finally { _changes.Release(); }
   }

   /// <summary>
   ///   Closes the project open for the worktree <paramref name="expected"/>, as <c>close_worktree</c> asks, and removes the
   ///   worktree when <paramref name="remove"/>. Whether it closed one, a start's included
   ///   (<see cref="PendingWorktree.CancelledForAClose"/>). A close returns once Rider's backend for it and the processes
   ///   that backend started have exited.
   /// </summary>
   public async Task<bool> CloseRequested(RegisteredWorktree expected, string path, bool remove, CancellationToken cancel)
   {
      if(remove) expected.RequireLinkedForRemoval();
      var closedAsItsStartEnded = false;
      if(_starting.TryGetValue(expected, out var starting))
      {
         if(!remove && !RegisteredWorktree.SamePath(starting.Solution, path))
            throw new InvalidOperationException($"The worktree is opening '{starting.Solution}'.");
         closedAsItsStartEnded = await starting.CancelledForAClose(cancel).caf();
      }
      await _changes.WaitAsync(cancel).caf();
      try
      {
         var current = Registration(path);
         if(current == null || current != expected) throw new InvalidOperationException("The Git worktree changed before it could be closed.");
         if(remove) await RequireNoOrdinaryRider(current, cancel).caf();
         if(!remove && _open.TryGetValue(current.Root, out var selected) && !RegisteredWorktree.SamePath(path, selected.SolutionPath))
            throw new InvalidOperationException($"The worktree serves '{selected.SolutionPath}'.");
         if(_open.TryGetValue(current.Root, out var opened)) await Close(opened, opened.Registration != current, cancel).caf();
         if(remove) await current.Remove(settings.Trusted).caf();
         return opened != null || closedAsItsStartEnded;
      }
      finally { _changes.Release(); }
   }

   /// <summary>
   ///   Ends the private Rider at once, saving nothing (<see cref="IPrivateRider.EndAtOnceAsync"/>), and takes every
   ///   worktree open in it out of use. Each opens again, cold, at its next call. The reason, <paramref name="why"/>,
   ///   can be an edit Rider is still applying past its time or a frontend that answered no rescan.
   /// </summary>
   /// <remarks>
   ///   Not under the lock of the other changes (<c>_changes</c>), which a close stuck on the Rider being ended can hold
   ///   for minutes. The maintenance closes the worktrees once no call holds them, as it closes one whose open failed.
   /// </remarks>
   public async Task EndThePrivateRiderAtOnce(string why)
   {
      Interlocked.Increment(ref _requestsToEndThePrivateRider);
      try
      {
         log.LogWarning("Ending the private Rider at once: {Why}", why);
         await host.EndAtOnceAsync(CancellationToken.None).caf();
         foreach(var worktree in _open.Values) worktree.EndedWithItsRider();
         // Each would wait out its warm-up's 15 minutes for the ended Rider's backend. The next call starts one anew.
         foreach(var starting in _starting.Values) starting.Cancel();
         log.LogWarning("Ended the private Rider: its {Count} worktrees open again at their next calls.", _open.Count);
      }
      finally { Interlocked.Decrement(ref _requestsToEndThePrivateRider); }
   }

   public async Task YieldToOrdinaryRider(string root, CancellationToken cancel)
   {
      if(!_open.ContainsKey(root) && !_starting.Keys.Any(it => RegisteredWorktree.SamePath(it.Root, root))) return;
      await _changes.WaitAsync(cancel).caf();
      try
      {
         if(_open.TryGetValue(root, out var same)) await Close(same, Registration(root) != same.Registration, cancel).caf();
      }
      finally { _changes.Release(); }
   }

   /// <summary>
   ///   Closes <paramref name="worktree"/>'s project in the private Rider, discarding its private settings when Git removed
   ///   or replaced the worktree, <paramref name="discard"/>, or its solution file is gone.
   /// </summary>
   /// <remarks>
   ///   The private Rider refuses to save a project whose solution file is gone ("Solution disappeared; discard the
   ///   original open instance"). Until 2026-12-11 such a close was retried, saving, every few seconds: for six hours for
   ///   a ClaudeTooling worktree whose branch renamed its solution, until the worktree was removed.
   /// </remarks>
   Task Close(ManagedWorktree worktree, bool discard, CancellationToken cancel)
   {
      worktree.BeginClose();
      return FinishClose(worktree, discard, cancel);
   }

   async Task FinishClose(ManagedWorktree worktree, bool discard, CancellationToken cancel)
   {
      var started = clock.GetTimestamp();
      try
      {
         await host.CloseAsync(worktree.SolutionPath, discard || worktree.SolutionFileIsGone, cancel).caf();
         if(_open.Count == 1) await host.StopAsync(cancel).caf();
         journal.Closed(worktree.Registration);
         _open.TryRemove(worktree.Registration.Root, out _);
         log.LogInformation("Closed {Solution} in {Seconds:0.0} seconds.", worktree.SolutionPath, clock.GetElapsedTime(started).TotalSeconds);
      }
      catch(Exception error) { worktree.RetryCloseLater(error.Message); throw; }
   }

   /// <summary>How often the maintenance asks the private Rider whether its caches of an open worktree's solution are corrupted.</summary>
   static readonly TimeSpan BetweenCacheChecks = TimeSpan.FromSeconds(15);

   /// <summary>How long the private Rider may take to answer that, before the maintenance goes on without it.</summary>
   static readonly TimeSpan HowLongACacheCheckMayTake = TimeSpan.FromSeconds(10);

   protected override async Task ExecuteAsync(CancellationToken stoppingToken)
   {
      using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
      var cachesChecked = clock.GetTimestamp();
      while(await timer.WaitForNextTickAsync(stoppingToken).caf())
      {
         if(clock.GetElapsedTime(cachesChecked) >= BetweenCacheChecks)
         {
            cachesChecked = clock.GetTimestamp();
            try { await NoteCorruptedCaches(stoppingToken).caf(); }
            catch(Exception ex) when(!stoppingToken.IsCancellationRequested) { log.LogWarning("Checking Rider's caches: {Reason}", ex.Message); }
         }

         if(!await _changes.WaitAsync(0, stoppingToken).caf()) continue;
         try
         {
            // Each worktree on its own: until 2026-11-25 one whose close kept failing ended the pass before the others.
            foreach(var item in _open.Values)
            {
               var previous = item.LastCloseFailure;
               if(clock.GetUtcNow() < previous?.RetryAt) continue;
               try
               {
                  var discard = Registration(item.Registration.Root) != item.Registration;
                  if(discard && _starting.TryGetValue(item.Registration, out var starting)) starting.Cancel();
                  if(item.Idle && (discard || !_starting.ContainsKey(item.Registration) &&
                                   (!item.Ready || item.NeedsReopening || item.IdleFor >= TimeSpan.FromSeconds(settings.IdleSeconds))))
                     await Close(item, discard, stoppingToken).caf();
               }
               catch(Exception ex) when(!stoppingToken.IsCancellationRequested)
               {
                  if(previous?.Reason != ex.Message)
                     log.LogWarning("Worktree maintenance of {Solution}: {Reason}", item.SolutionPath, ex.Message);
               }
            }
         }
         finally { _changes.Release(); }
      }
   }

   /// <summary>
   ///   Marks each open worktree whose caches its backend's health says are corrupted, so that it is opened again,
   ///   with new ones, as soon as no call uses it (<see cref="ManagedWorktree.CachesCorrupted"/>).
   /// </summary>
   async Task NoteCorruptedCaches(CancellationToken stopping)
   {
      var open = Open.Where(it => !it.CachesCorrupted).ToList();
      if(open.Count == 0) return;
      using var within = CancellationTokenSource.CreateLinkedTokenSource(stopping);
      within.CancelAfter(HowLongACacheCheckMayTake);
      var rows = await Task.WhenAll(open.Select(it => it.Health(within.Token))).caf();
      foreach(var (worktree, _) in open.Zip(rows).Where(it => (bool?)it.Second?["cachesCorrupted"] == true))
      {
         worktree.MarkCachesCorrupted();
         log.LogWarning("Rider's caches of {Solution} are corrupted: it is opened again once no call uses it.", worktree.SolutionPath);
      }
   }

   /// <summary>How long a worktree's backend may take to answer for the primary's health before its row says it is unreachable.</summary>
   static readonly TimeSpan HowLongABackendMayTakeToAnswerForHealth = TimeSpan.FromSeconds(5);

   /// <summary>
   ///   A row of each worktree's solution for the primary's <c>/health</c>, from the worktree's own backend, once Rider
   ///   has opened it: or its name and path, unreachable, from a backend that doesn't answer it in a few seconds, or
   ///   answers it with an HTTP error, as a cluster's primary reports a peer that doesn't answer.
   /// </summary>
   /// <remarks>
   ///   One backend's failure is its own row's, not the whole health's: on 2026-11-24, with the machine's CPU at 100%,
   ///   a <c>/health</c> answered with a 500 (<see cref="RiderEndpoint.Health"/>), and the primary's health now asks
   ///   every worktree's backend.
   /// </remarks>
   public async Task<JObject[]> Health(CancellationToken cancel) =>
      await Task.WhenAll(_open.Values.Where(it => it.Backend != null).Select(async worktree =>
      {
         using var within = CancellationTokenSource.CreateLinkedTokenSource(cancel);
         within.CancelAfter(HowLongABackendMayTakeToAnswerForHealth);
         try
         {
            if(await worktree.Health(within.Token).caf() is { } row) return row;
         }
         catch(OperationCanceledException) when(!cancel.IsCancellationRequested) { } // Not in time: its row says so.
         catch(HttpRequestException) { } // An HTTP error: its row says it doesn't answer.
         return new JObject { ["name"] = Path.GetFileNameWithoutExtension(worktree.SolutionPath), ["path"] = worktree.SolutionPath, ["reachable"] = false };
      })).caf();

   public override async Task StopAsync(CancellationToken cancel)
   {
      await base.StopAsync(cancel).caf();
      // ApplicationStopping cancels warm-ups. Their cleanup needs _changes and can still write the journal.
      await Task.WhenAll(_starting.Values.Select(it => it.WaitUntilFinished())).WaitAsync(cancel).caf();
      await _changes.WaitAsync(cancel).caf();
      try
      {
         while(_open.Values.Any(it => !it.Idle)) await Task.Delay(100, cancel).caf();
         await journal.Recover(host, settings, cancel).caf();
      }
      finally { _changes.Release(); }
   }

   public override void Dispose()
   {
      _changes.Dispose();
      base.Dispose();
   }
}
