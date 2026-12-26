using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Royder.Primary.Transport;
using Compze.Threading.Tasks;

namespace Royder.Primary.Hosting;

/// <summary>
///   The base port of the private Rider's backends, such as 24720, which the standalone primary holds as their cluster's
///   primary: each backend then serves its own worktree's solution at a port of its own, as a peer, and registers it
///   here. The primary sends each call straight to the backend of its worktree, and closing a worktree ends only its
///   own backend.
/// </summary>
/// <remarks>
///   Every backend of a Rider runs Royder's server, and the first to bind the base port becomes its cluster's primary,
///   relaying the calls for the other backends' solutions ("Multi-solution support within a Rider plugin cluster"
///   in the airule <c>Fprojs/Royder/CLAUDE</c>). Until 2026-12-07 one of the private Rider's backends did so: closing its worktree cut every call it was
///   relaying, and another backend's watchdog took the port over up to 30 seconds later. An <c>apply_suggestions</c> over
///   64 files landed, and its agent was told "An existing connection was forcibly closed by the remote host". The port
///   changed hands 12 times that day.
/// </remarks>
/// <remarks>
///   Held through http.sys, where the backends' own servers listen too (<see cref="HttpListener"/>): a backend that
///   tries the port is refused, and takes the next one. Held from before the private Rider starts until the primary's
///   process ends, once it has stopped its private Rider: a backend that found the port free would take it, and relay the
///   others' calls again. The private Rider's supervisor checks that the primary starting it holds the port.
///   On the port, the primary answers what a peer asks its cluster's primary: <c>internal/status</c>, which a peer's
///   watchdog asks every 30 seconds, and <c>internal/register</c> and <c>internal/deregister</c>, which a peer sends as
///   its solution opens and closes, and again with each new tools build.
/// </remarks>
sealed class PrivateRiderBasePort(SharedRiderSettings settings, ILogger<PrivateRiderBasePort> log) : IDisposable
{
   /// <summary>How long it waits before trying again to take the port, while another process holds it.</summary>
   static readonly TimeSpan BetweenTries = TimeSpan.FromMilliseconds(500);

   readonly SemaphoreSlim _taking = new(1);
   readonly ConcurrentDictionary<string, Registration> _registered = new(StringComparer.OrdinalIgnoreCase);
   HttpListener? _listener;

   /// <summary>The port's number: the settings' <see cref="SharedRiderSettings.BackendMcpPort"/>.</summary>
   public int Number => settings.BackendMcpPort;

   /// <summary>
   ///   Returns once this primary holds the port, taking it if it doesn't yet. While another process holds it, such as a
   ///   backend of a private Rider whose primary ended before it could stop it, it tries again every half second, and
   ///   tells <paramref name="whileTaken"/> what it waits for.
   /// </summary>
   public async Task Held(Action<string> whileTaken, CancellationToken cancel)
   {
      await _taking.WaitAsync(cancel).caf();
      try
      {
         while(_listener == null)
         {
            _listener = TryListen(Number);
            if(_listener != null)
            {
               _ = Answering(_listener);
               log.LogInformation("Holding the private Rider's base port {Port} as its backends' cluster primary.", Number);
            }
            else
            {
               whileTaken($"the private Rider's base port {Number}, which another process holds, to be free");
               await Task.Delay(BetweenTries, cancel).caf();
            }
         }
      }
      finally { _taking.Release(); }
   }

   /// <summary>
   ///   Returns null if a backend can register its HTTP prefix. A socket bound without listening is absent
   ///   from the TCP listener table, and another HTTP prefix can share a port. Each probe releases the prefix.
   /// </summary>
   public string? GetBackendPortError()
   {
      var last = Number + RiderBackendCluster.BackendPortCount;
      for(var port = Number + 1; port <= last; port++)
      {
         using var probe = TryListen(port);
         if(probe != null) return null;
      }
      return $"No private Rider backend ports ({Number + 1}-{last}) are available.";
   }

   HttpListener? TryListen(int port)
   {
      var listener = new HttpListener();
      try
      {
         listener.Prefixes.Add($"http://127.0.0.1:{port}/");
         listener.Start();
         return listener;
      }
      // Another registration (183), socket (32) or URL reservation denying access (5).
      // The backend can skip a denied prefix. Denial on the required base port must fail immediately.
      catch(HttpListenerException taken) when(taken.ErrorCode is 183 or 32 || taken.ErrorCode == 5 && port != Number)
      {
         listener.Close();
         return null;
      }
      catch
      {
         listener.Close();
         throw;
      }
   }

   /// <summary>Answers each request on the port, until the primary ends and closes it.</summary>
   async Task Answering(HttpListener listener)
   {
      while(true)
      {
         HttpListenerContext context;
         try { context = await listener.GetContextAsync().caf(); }
         // Closed as the primary ends: what a waiting accept, and the next one, throw, as experiments/WhatClosingThrows observed.
         catch(ObjectDisposedException) when(!listener.IsListening) { return; }
#pragma warning disable CA1031 //review: the guard around accepting one request, in a loop whose next requests must go on being answered: the failure goes to the log.
         catch(Exception failure)
         {
            log.LogWarning("Accepting a request on the private Rider's base port {Port}: {Reason}", Number, failure.Message);
            await Task.Delay(BetweenTries).caf();
            continue;
         }
#pragma warning restore CA1031
         _ = Answer(context);
      }
   }

   /// <summary>
   ///   Answers a backend's request, or aborts its connection when that fails, which the log says why. Refuses any but a
   ///   POST, such as the <c>GET /health</c> by which the launcher's status of a Rider reads whether it is indexed: on
   ///   the base port of a packaged Rider no backend answers it.
   /// </summary>
   async Task Answer(HttpListenerContext context)
   {
      try
      {
         if(context.Request.HttpMethod != "POST")
         {
            context.Response.StatusCode = 405;
            context.Response.AddHeader("Allow", "POST");
            context.Response.Close();
            return;
         }
         using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
         var body = Encoding.UTF8.GetBytes(AnswerTo(JObject.Parse(await reader.ReadToEndAsync().caf())).ToString(Formatting.None));
         context.Response.ContentType = "application/json";
         context.Response.ContentLength64 = body.Length;
         await context.Response.OutputStream.WriteAsync(body).caf();
         context.Response.Close();
      }
#pragma warning disable CA1031 //review: the boundary of a backend's request, which nothing else awaits: the backend sees its connection aborted, and the log says why, as a backend's watchdog reads only whether it was answered.
      catch(Exception failure)
      {
         log.LogWarning("Answering a request on the private Rider's base port {Port}: {Reason}", Number, failure.Message);
         context.Response.Abort();
      }
#pragma warning restore CA1031
   }

   JObject AnswerTo(JObject request)
   {
      var id = request["id"] ?? JValue.CreateNull();
      var parameters = request["params"] as JObject ?? [];
      switch((string?)request["method"])
      {
         case "internal/status":
            return Rpc.Result(id, new JObject
            {
               ["port"] = Number, ["role"] = "primary", ["pid"] = Environment.ProcessId,
               ["solutions"] = new JArray(_registered.Values.Select(it => it.Row))
            });
         case "internal/register":
            if((int?)parameters["port"] is { } port && (string?)parameters["solutionPath"] is { } path)
            {
               _registered[path] = new Registration((string?)parameters["solutionName"], path, port);
               log.LogInformation("The private Rider's backend on port {BackendPort} registered {Solution}.", port, path);
            }
            return Rpc.Result(id, new JObject { ["ok"] = true });
         case "internal/deregister":
            if((string?)parameters["solutionPath"] is { } closed && _registered.TryRemove(closed, out var registration))
               log.LogInformation("The private Rider's backend on port {BackendPort} deregistered {Solution}.", registration.Port, closed);
            return Rpc.Result(id, new JObject { ["ok"] = true });
         default:
            return Rpc.Error(id, -32601, $"The standalone primary holds port {Number} for the private Rider's backends, and answers only their internal methods here: "
                                       + "call a backend at its own port.");
      }
   }

   public void Dispose()
   {
      _listener?.Close();
      _taking.Dispose();
   }

   /// <summary>A solution a backend registered: its name, its path, and the backend's own port.</summary>
   sealed record Registration(string? Name, string Path, int Port)
   {
      /// <summary>Its row in <c>internal/status</c>, as a cluster's primary lists a peer's solution.</summary>
      public JObject Row => new() { ["name"] = Name, ["path"] = Path, ["port"] = Port, ["local"] = false };
   }
}
