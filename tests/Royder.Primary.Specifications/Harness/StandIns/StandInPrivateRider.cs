using System.Collections.Concurrent;
using Newtonsoft.Json.Linq;
using Royder.Primary.Hosting;
using Royder.Primary.Worktrees;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   A stand-in for the private Rider: it opens and closes solutions at once, as the primary asks it to, and its backend
///   answers at the port the primary's settings name for it (<c>backendMcpPort</c>), with each open solution indexed and
///   served by the staged tools, until a specification has it say otherwise.
/// </summary>
sealed class StandInPrivateRider(string toolsBuild, string stagedHost) : AStandInRider(StandInPort.ForThePrivateRider), IPrivateRider
{
   readonly ConcurrentDictionary<string, string> _open = new(StringComparer.OrdinalIgnoreCase);
   readonly ConcurrentQueue<string> _opened = new();
   readonly ConcurrentQueue<Closing> _closed = new();
   int _healthPolls;

   /// <summary>A close the primary asked for: the solution, and whether its project's private settings were discarded.</summary>
   public sealed record Closing(string Solution, bool Discarded);

   /// <summary>The solutions the primary had it open, in order.</summary>
   public string[] Opened => [.._opened];

   /// <summary>The closes the primary asked for, in order.</summary>
   public Closing[] Closed => [.._closed];

   public int HealthPolls => Volatile.Read(ref _healthPolls);

   /// <summary>Whether it runs: from the first open until the primary stops it, or ends it at once.</summary>
   public bool Running { get; private set; }

   /// <summary>How often the primary ended it at once, saving nothing, as for an edit Rider was still applying past its time.</summary>
   public int EndedAtOnce { get; private set; }

   /// <summary>Its backend's row of each open solution, made from the row of a solution it is ready for: null for none.</summary>
   public Func<JObject, JObject?> AsItReportsTheRow { get; set; } = row => row;

   /// <summary>Why it fails to open a solution, when a specification has it fail.</summary>
   public string? FailsToOpenBecause { get; set; }

   /// <summary>What the private Rider is still doing for an open, including finishing a cancelled open command.</summary>
   public Func<CancellationToken, Task> WhileOpening { private get; set; } = _ => Task.CompletedTask;

   /// <summary>Holds each open until the returned action releases it or the primary cancels it.</summary>
   public Action HoldTheOpens()
   {
      var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      WhileOpening = gate.Task.WaitAsync;
      return gate.SetResult;
   }

   public Action? OnStopping { private get; set; }

   public async Task OpenAsync(RegisteredWorktree checkout, string solutionPath, CancellationToken cancellation)
   {
      _opened.Enqueue(solutionPath);
      Running = true;
      await WhileOpening(cancellation);
      if(FailsToOpenBecause != null) throw new InvalidOperationException(FailsToOpenBecause);
      _open[solutionPath] = solutionPath;
   }

   public Task CloseAsync(string solutionPath, bool discard, CancellationToken cancellation)
   {
      _closed.Enqueue(new Closing(solutionPath, discard));
      _open.TryRemove(solutionPath, out _);
      return Task.CompletedTask;
   }

   public Task StopAsync(CancellationToken cancellation)
   {
      OnStopping?.Invoke();
      Running = false;
      return Task.CompletedTask;
   }

   /// <summary>Ends it with every solution it has open, as its job's processes end.</summary>
   public Task EndAtOnceAsync(CancellationToken cancellation)
   {
      EndedAtOnce++;
      Running = false;
      _open.Clear();
      return Task.CompletedTask;
   }

   protected override IEnumerable<JObject> HealthRows()
   {
      Interlocked.Increment(ref _healthPolls);
      return _open.Keys.Select(it => AsItReportsTheRow(new JObject
      {
         ["path"] = it, ["indexing"] = false,
         ["tools"] = new JObject { ["build"] = toolsBuild, ["host"] = stagedHost },
         ["sourceGeneratorsReady"] = true
      })).OfType<JObject>();
   }

   protected override string Answer(string tool, JObject arguments) => $"The private Rider answered {tool} for {arguments["solutionName"]}";

}
