using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Compze.Threading.Tasks;

namespace Royder.Primary.Hosting;

/// <summary>
///   The backends of one private Rider generation, each serving one solution at a port of its own, as a peer of the
///   standalone primary, which holds the cluster's base port (<see cref="PrivateRiderBasePort"/>). Each is found by its
///   own word, at the port it answers on.
/// </summary>
internal sealed class RiderBackendCluster(HttpClient http, RiderGeneration generation)
{
   /// <summary>How long a backend may take, once Rider opens its solution, to answer for it with this generation's tools.</summary>
   static readonly TimeSpan HowLongABackendMayTakeToServe = TimeSpan.FromMinutes(4);

   async Task<JsonNode?> Call(int port, string method, object parameters, CancellationToken cancellation)
   {
      using var call = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
      call.CancelAfter(TimeSpan.FromSeconds(5));
      try
      {
         using var response = await http.PostAsJsonAsync($"http://127.0.0.1:{port}/",
            new { jsonrpc = "2.0", id = 1, method, @params = parameters },call.Token).caf();
         if(!response.IsSuccessStatusCode) return null;
         return (await response.Content.ReadFromJsonAsync<JsonObject>(call.Token).caf())?["result"];
      }
      catch(HttpRequestException) { return null; } // A port no backend listens on yet, or any more.
      catch(OperationCanceledException) when(!cancellation.IsCancellationRequested) { return null; }
   }

   /// <summary>How many ports the cluster's servers take, from its base port on: as many as a backend tries when binding.</summary>
   public const int PortsOfTheCluster = 10;

   /// <summary>The primary holds the base port. Each remaining port serves one private worktree.</summary>
   public const int BackendPortCount = PortsOfTheCluster - 1;

   /// <summary>
   ///   The backends of the private Rider that serve a solution, each by its own word: the server on one of the
   ///   cluster's ports that answers <c>internal/status</c> with the process ID of a live backend of the job, and its
   ///   local solution.
   /// </summary>
   /// <remarks>
   ///   Until 2026-11-25 the primary read this from each backend's log: the line announcing its port, and the line
   ///   naming the solution it opened. The log of the backend that opened <c>~/.claude</c> at 22:38 on 2026-11-24 had
   ///   no line announcing its port, and Rider keeps a backend's log, verbose here, in seven files of 50 MB: one backend
   ///   wrote 150 MB in an hour and a half, after which its first lines are gone. A backend it could not identify made
   ///   its own open wait four minutes and fail, and every close after it wait four minutes for it and fail.
   /// </remarks>
   /// <remarks>
   ///   The base port is asked too, which the primary holds, and which answers with its own process: a backend holds it
   ///   only in a private Rider whose primary ended without stopping it, which the next primary's recovery closes.
   /// </remarks>
   public async Task<IReadOnlyList<RiderGeneration.Backend>> Backends(CancellationToken cancellation) =>
      [.. (await Serving(cancellation).caf()).Select(it => it.Backend)];

   /// <summary>
   ///   The backend of <paramref name="solution"/>, once it serves it with this generation's tools: it has the
   ///   solution open, and answers at a port of its own.
   /// </summary>
   /// <remarks>
   ///   Only the requested solution's backend is waited for. Until 2026-11-24 every backend had to be verified: one whose
   ///   worktree Git had removed under it kept every other open in the JVM waiting out the four minutes, and three agents
   ///   got "still opening" for 10 to 40 minutes.
   /// </remarks>
   public async Task<RiderGeneration.Backend> BackendOf(string solution, CancellationToken cancellation)
   {
      var timer = Stopwatch.StartNew();
      while(timer.Elapsed < HowLongABackendMayTakeToServe)
      {
         cancellation.ThrowIfCancellationRequested();
         generation.AssertRunning();
         var serving = (await Serving(cancellation).caf()).FirstOrDefault(it => RiderGeneration.Same(it.Backend.Solution, solution));
         if(serving.Backend != null && generation.Serves(serving.Health)) return serving.Backend;
         await Task.Delay(500,cancellation).caf();
      }
      throw new TimeoutException($"No backend of the private Rider served '{solution}' with its tools within {HowLongABackendMayTakeToServe.TotalMinutes} minutes, "
                               + $"at a port from {generation.Launch.RoyderPort} on.");
   }

   /// <summary>Each backend found on the cluster's ports, with its health of the solution it serves.</summary>
   async Task<IReadOnlyList<(RiderGeneration.Backend Backend, JsonNode Health)>> Serving(CancellationToken cancellation)
   {
      var processes = generation.LiveBackendProcesses();
      if(processes.Count == 0) return [];
      var ports = Enumerable.Range(generation.Launch.RoyderPort, PortsOfTheCluster).ToArray();
      var answers = await Task.WhenAll(ports.Select(port => Call(port, "internal/status", new {}, cancellation))).caf();
      var found = new List<(RiderGeneration.Backend, JsonNode)>();
      foreach(var (port, status) in ports.Zip(answers))
      {
         if(status?["pid"]?.GetValue<int>() is not {} pid || processes.FirstOrDefault(it => it.Pid == pid) is not {} process) continue;
         var local = (status["solutions"] as JsonArray)?.FirstOrDefault(it => it?["local"]?.GetValue<bool>() == true);
         if(local?["path"]?.GetValue<string>() is {} solution) found.Add((new RiderGeneration.Backend(solution, port, process), local));
      }
      return found;
   }
}
