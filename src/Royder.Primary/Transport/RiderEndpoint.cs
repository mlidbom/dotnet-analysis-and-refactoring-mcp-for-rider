using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Compze.Threading.Tasks;

namespace Royder.Primary.Transport;

/// <summary>The ordinary Royder protocol at a known loopback port, including the peers that endpoint routes to.</summary>
sealed class RiderEndpoint(HttpClient http, int port)
{
   readonly Uri _address = new($"http://127.0.0.1:{port}/");
   public int Port { get; } = port;

   /// <summary>How long <see cref="SendOnceThePortListens"/> waits for the port: its takeover by a peer, and a margin.</summary>
   static readonly TimeSpan HowLongAPortMayRefuse = TimeSpan.FromSeconds(40);

   /// <summary>
   ///   The answer to the request <paramref name="request"/> makes, made anew and sent again while the port refuses
   ///   connections, for at most <see cref="HowLongAPortMayRefuse"/>: such as with the time left of the caller's deadline.
   ///   A refused connection delivered nothing, so an edit is never sent twice. <paramref name="waiting"/> ends the wait,
   ///   not a request once sent.
   /// </summary>
   /// <remarks>
   ///   Each of a Rider's backends loads Royder, and the first to start serves the port, routing to the others' ports.
   ///   When its solution closes, the port refuses connections until another backend's watchdog takes it over, up to 30
   ///   seconds later. On 2026-12-02 an agent's rename in one worktree was refused so for 26 seconds, while the private
   ///   Rider closed another worktree's project, and the primary then closed the agent's project too, as lost: its retry
   ///   waited for Rider to open it again.
   /// </remarks>
   /// <remarks>
   ///   For the desktop Riders' port. Since 2026-12-07 the primary calls each of the private Rider's backends at its own
   ///   port, and holds the private Rider's base port itself (<see cref="Hosting.PrivateRiderBasePort"/>): a backend's
   ///   port refusing a connection means the backend has gone.
   /// </remarks>
   public async Task<JObject> SendOnceThePortListens(Func<JObject> request, CancellationToken waiting)
   {
      var started = Stopwatch.GetTimestamp();
      while(true)
      {
         try { return await Send(request(), CancellationToken.None).caf(); }
         catch(HttpRequestException ex) when(ex.GetBaseException() is SocketException { SocketErrorCode: SocketError.ConnectionRefused } &&
                                            Stopwatch.GetElapsedTime(started) < HowLongAPortMayRefuse)
         {
            await Task.Delay(TimeSpan.FromSeconds(1), waiting).caf();
         }
      }
   }

   public async Task<JObject> Send(JObject request, CancellationToken cancellation)
   {
      using var body = new StringContent(request.ToString(Formatting.None), Encoding.UTF8, "application/json");
      using var response = await http.PostAsync(_address, body, cancellation).caf();
      response.EnsureSuccessStatusCode();
      return JObject.Parse(await response.Content.ReadAsStringAsync(cancellation).caf());
   }

   /// <summary>The endpoint's <c>/health</c>; null while nothing there answers, such as while a peer takes over its port.</summary>
   /// <remarks>
   ///   A connection reset counts as nothing answering too. On 2026-11-24, with the machine's CPU at 100%, one failed the
   ///   primary's own <c>/health</c> with a 500, which ended an update of the primary; and the warm-up polls this, which it
   ///   would have failed.
   /// </remarks>
   public async Task<JObject?> Health(CancellationToken cancellation)
   {
      try { return JObject.Parse(await http.GetStringAsync(new Uri(_address, "health"), cancellation).caf()); }
      catch(HttpRequestException ex) when(ex.GetBaseException() is SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.ConnectionReset }) { return null; }
   }

   public async Task<JArray> Catalog(CancellationToken cancellation)
   {
      var reply = await Send(Rpc.Request("tools/list"), cancellation).caf();
      return reply.SelectToken("result.tools") as JArray ?? throw new InvalidDataException($"Royder on port {Port} supplied no tool catalog.");
   }

   public async Task<JArray> Listed(CancellationToken cancellation)
   {
      var reply = await Send(Rpc.Request("tools/call", new JObject { ["name"] = "list_solutions" }), cancellation).caf();
      return JObject.Parse(Rpc.TextOf(reply))["solutions"] as JArray ?? throw new InvalidDataException("Missing list of Rider solutions.");
   }
}
