using System.Collections.Concurrent;
using Newtonsoft.Json.Linq;
using Royder.Primary.Hosting;
using Royder.Primary.Transport;
using Royder.Primary.Worktrees;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   A stand-in for the private Rider: it opens and closes solutions at once, as the primary asks it to, and serves each
///   open solution from a backend of its own, at a port of its own, as a peer of the cluster whose base port the primary
///   holds. Each solution is indexed and served by the staged tools, until a specification has it say otherwise.
/// </summary>
sealed class StandInPrivateRider(string toolsBuild, string stagedHost) : AStandInRider, IPrivateRider, IAsyncDisposable
{
   readonly ConcurrentDictionary<string, string> _open = new(StringComparer.OrdinalIgnoreCase);
   readonly ConcurrentDictionary<string, StandInServer> _backends = new(StringComparer.OrdinalIgnoreCase);
   readonly ConcurrentQueue<string> _opened = new();
   readonly ConcurrentQueue<Closing> _closed = new();
   readonly HttpClient _http = PrimaryServices.RiderClient();
   int _healthPolls;

   /// <summary>
   ///   The base port of its backends' cluster, which the primary's settings name (<c>backendMcpPort</c>) and the primary
   ///   holds: free as the specification starts.
   /// </summary>
   public int BasePort { get; } = StandInPort.AFreeOneForTheBaseOfThePrivateRider();

   /// <summary>A close the primary asked for: the solution, and whether its project's private settings were discarded.</summary>
   public sealed record Closing(string Solution, bool Discarded);

   /// <summary>The solutions the primary had it open, in order.</summary>
   public string[] Opened => [.._opened];

   /// <summary>
   ///   The closes the primary asked for, in order, those it refused included: as the private Rider does, it refuses a
   ///   close that keeps the private settings of a solution whose file is gone.
   /// </summary>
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

   /// <summary>Why a close is refused, while a specification keeps it from succeeding.</summary>
   public string? FailsToCloseBecause { get; set; }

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

   /// <summary>What must finish before the private Rider's processes end, as when waiting for its supervisor.</summary>
   public Task WhileEndingAtOnce { private get; set; } = Task.CompletedTask;

   /// <summary>The port of the backend that serves <paramref name="solution"/>.</summary>
   public int PortOfTheBackendOf(string solution) => _backends[solution].Port;

   /// <summary>Whether a backend serves <paramref name="solution"/>: from its open until its close, or its backend's end.</summary>
   public bool HasABackendFor(string solution) => _backends.ContainsKey(solution);

   public async Task<RiderEndpoint> OpenAsync(RegisteredWorktree checkout, string solutionPath, Action<string> waitsFor, CancellationToken cancellation)
   {
      _opened.Enqueue(solutionPath);
      Running = true;
      await WhileOpening(cancellation);
      if(FailsToOpenBecause != null) throw new InvalidOperationException(FailsToOpenBecause);
      _open[solutionPath] = solutionPath;
      var backend = await StandInServer.Serving(this, StandInPort.ForThePrivateRider(), solutionPath);
      _backends[solutionPath] = backend;
      return new RiderEndpoint(_http, backend.Port);
   }

   public async Task CloseAsync(string solutionPath, bool discard, CancellationToken cancellation)
   {
      _closed.Enqueue(new Closing(solutionPath, discard));
      if(FailsToCloseBecause != null) throw new InvalidOperationException(FailsToCloseBecause);
      if(!discard && !File.Exists(solutionPath))
         throw new InvalidOperationException("Private Rider close failed: Private Rider close returned HTTP 409: Solution disappeared; discard the original open instance");
      _open.TryRemove(solutionPath, out _);
      await EndsTheBackendOf(solutionPath);
   }

   public async Task StopAsync(CancellationToken cancellation)
   {
      OnStopping?.Invoke();
      Running = false;
      _open.Clear();
      await EndsEveryBackend();
   }

   /// <summary>Ends it with every solution it has open, as its job's processes end.</summary>
   public async Task EndAtOnceAsync(CancellationToken cancellation)
   {
      EndedAtOnce++;
      await WhileEndingAtOnce.WaitAsync(cancellation);
      Running = false;
      _open.Clear();
      await EndsEveryBackend();
   }

   /// <summary>Ends the backend of <paramref name="solution"/>, as its process ends: a call it still holds loses its connection.</summary>
   public async Task EndsTheBackendOf(string solution)
   {
      if(_backends.TryRemove(solution, out var backend)) await backend.DisposeAsync();
   }

   async Task EndsEveryBackend()
   {
      foreach(var solution in _backends.Keys) await EndsTheBackendOf(solution);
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

   public async ValueTask DisposeAsync()
   {
      using var http = _http;
      await EndsEveryBackend();
   }
}
