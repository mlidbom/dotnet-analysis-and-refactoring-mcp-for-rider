#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.Application.Threading;
using JetBrains.Application.Threading.Tasks;
using JetBrains.IDE;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.Rd.Tasks;
using JetBrains.ReSharper.Feature.Services.Protocol;
using JetBrains.Rider.Model;
using JetBrains.Util;
using JetBrains.Util.Logging;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   Rider's frontend asked to rescan paths on disk, as it does when its file watcher sees a change: new files reach the
///   project model, and changed ones Rider's copies, some time after.
/// </summary>
/// <remarks>
///   It queues them (debounced by 200 ms) and returns. A late answer still tells us the frontend is alive.
/// </remarks>
sealed class Rescans(ISolution solution, IShellLocks locks, Lifetime lifetime, TimeSpan holdAnswers, Lifetime? faultLifetime = null)
{
   static readonly ILogger Log = Logger.GetLogger<Rescans>();

   static readonly TimeSpan RefreshTimeout = TimeSpan.FromSeconds(5);
   static readonly TimeSpan BetweenRescans = TimeSpan.FromSeconds(1);

   readonly ISolution _solution = solution;
   readonly IShellLocks _locks = locks;
   readonly Lifetime _lifetime = lifetime;
   readonly Lifetime _faultLifetime = faultLifetime ?? lifetime;
   readonly TimeSpan _holdAnswers = holdAnswers;
   readonly ConcurrentQueue<(Stopwatch SinceSent, Task Answer)> _requests = new();
   readonly ConcurrentQueue<Rescans> _checks = new();

   /// <summary>Only the originating call can hold answers for a specification. Retries after it ends reach Rider.</summary>
   public Rescans ForCheck(Lifetime check) => new(_solution, _locks, check, _holdAnswers, _lifetime);

   /// <summary>A call also sees the requests of every project model check it joins, including late replies.</summary>
   public void Include(Rescans check) => _checks.Enqueue(check);

   /// <summary>
   ///   The frontend had at least one full timeout to answer a dispatched request and has answered none.
   ///   Time spent waiting for the backend's main thread to send a request tells us nothing about the frontend.
   ///   Count even an answer after <see cref="RefreshTimeout"/>, while the edit waits for a retry.
   /// </summary>
   public bool AllStillUnanswered
   {
      get
      {
         var requests = _requests.Concat(_checks.SelectMany(it => it._requests)).ToArray();
         return requests.Any(it => it.SinceSent.Elapsed >= RefreshTimeout) && requests.All(it => !it.Answer.IsCompleted);
      }
   }

   /// <summary>Keep asking until the frontend answers in time or the call stops waiting.</summary>
   public async Task UntilAnswered(IReadOnlyCollection<string> paths, Lifetime waiting)
   {
      while(await Request(paths).ConfigureAwait(false) == Rescan.Unanswered)
         await Task.Delay(BetweenRescans, waiting).ConfigureAwait(false);
   }

   /// <summary>Asks the frontend to rescan <paramref name="paths"/>, and waits for its answer, up to <see cref="RefreshTimeout"/>.</summary>
   public async Task<Rescan> Request(IReadOnlyCollection<string> paths)
   {
      var refresh = _locks.Tasks.StartNew(_lifetime, Scheduling.MainGuard, () =>
      {
         var held = _holdAnswers > TimeSpan.Zero && _faultLifetime.IsAlive;
         var answer = held ? Task.Delay(_holdAnswers, _lifetime) : AskTheFrontend(paths);
         _requests.Enqueue((Stopwatch.StartNew(), answer));
         return answer;
      });

      var asked = Stopwatch.StartNew();
      // Whether it ended, not how: awaited, a failed one throws its failure.
      if(await refresh.EndsWithin(RefreshTimeout).ConfigureAwait(false))
      {
         await refresh.ConfigureAwait(false);
         Log.Verbose($"Rider's frontend answered a rescan of {paths.Count} paths in {asked.ElapsedMilliseconds} ms.");
         return Rescan.Answered;
      }

      Log.Warn($"Rider's frontend didn't answer a rescan of {paths.Count} paths within {RefreshTimeout.TotalSeconds} s.");
      return Rescan.Unanswered;
   }

   Task AskTheFrontend(IReadOnlyCollection<string> paths)
   {
      var request = new RdFsRefreshRequest([.. paths.Select(it => VirtualFileSystemPath.Parse(it, InteractionContext.SolutionContext).ToRd())], false);
      return _solution.GetProtocolSolution().GetFileSystemModel().RefreshPaths.Start(_lifetime, request).AsTask();
   }
}

/// <summary>How a request of <see cref="Rescans"/> went.</summary>
enum Rescan
{
   /// <summary>Rider's frontend answered it: it has queued the paths, and takes them in some time after.</summary>
   Answered,

   /// <summary>
   ///   Rider didn't answer it in time: its frontend was busy, as on 2026-12-02, when it didn't answer a rescan of 683
   ///   files a rename had just saved, and the next edit then waited on it for good; or its backend's main thread, which
   ///   sends the request, was.
   /// </summary>
   Unanswered
}
