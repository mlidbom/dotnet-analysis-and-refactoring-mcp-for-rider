using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using JetBrains.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using DotNetAnalysisAndRefactoringMcp.Swapping;
using DotNetAnalysisAndRefactoringMcp.Threading;
using DotNetAnalysisAndRefactoringMcp.Tools;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   This Rider's MCP server: the HTTP listener, the clients' event streams, and the solutions registered with it, this
///   Rider's and the peers'. Every request it hands to the current tools build, which has the protocol.
/// </summary>
/// <remarks>
///   Only what must outlive a tools build is here, so that a change to the protocol is a deploy and not a Rider
///   restart: see "The host stays minimal" in the rule on developing the plugin.
/// </remarks>
public class McpHttpServer : IDisposable
{
   readonly ICriticalSection _listenerChanges = new CriticalSection();
   volatile HttpListener _listener;
   volatile bool _disposed;
   readonly ILogger _logger;
   readonly SwappableTools _swappableTools;
   readonly IThreadShared<Registrations> _registrations = ThreadShared.New(new Registrations());
   readonly string _sessionId;
   readonly IThreadShared<List<ServerEventStream>> _eventStreams = ThreadShared.New(new List<ServerEventStream>());

   public McpHttpServer(int port, int primaryPort, ILogger logger, SwappableTools swappableTools)
   {
      Port = port;
      PrimaryPort = primaryPort;
      _logger = logger;
      _swappableTools = swappableTools;
      _sessionId = Guid.NewGuid().ToString("N");
   }

   /// <inheritdoc cref="IMcpServer.Port"/>
   public int Port { get; }

   /// <inheritdoc cref="IMcpServer.PrimaryPort"/>
   public int PrimaryPort { get; }

   /// <inheritdoc cref="IMcpServer.IsPrimary"/>
   public bool IsPrimary => Port == PrimaryPort;

   /// <summary>Registers a solution of this Rider, and registers it with the primary too when this server is a peer.</summary>
   public void RegisterSolution(McpServerComponent solution)
   {
      _registrations.Locked(it => it.Solutions[solution.FilePath] = solution);
      _logger.Info($"Registered solution '{solution.Name}' locally on port {Port}");
      if(!IsPrimary)
         WithThePrimary(solution, "registering with", (lease, server, leased) => lease.RegisterWithThePrimary(server, leased));
   }

   public void UnregisterSolution(McpServerComponent solution)
   {
      _registrations.Locked(it => it.Solutions.Remove(solution.FilePath));
      if(!IsPrimary)
         WithThePrimary(solution, "deregistering from", (lease, server, leased) => lease.DeregisterFromThePrimary(server, leased));
   }

   /// <summary>
   ///   The clients are told on the primary, which they connect to. A peer registers its solutions with the primary
   ///   again, with the new build's tools, and the primary tells the clients.
   /// </summary>
   public void ToolsSwapped()
   {
      if(IsPrimary)
      {
         NotifyToolsChanged();
         return;
      }

      foreach(var solution in LocalSolutions())
         WithThePrimary(solution, "registering with", (lease, server, leased) => lease.RegisterWithThePrimary(server, leased));
   }

   /// <summary>Copies this Rider's solutions to the server that takes over the primary's port from this peer.</summary>
   public void TransferRegistrationsTo(McpHttpServer target)
   {
      foreach(var solution in LocalSolutions())
         target.RegisterSolution(solution);
   }

   /// <summary>
   /// Tells every client with an event stream open (a GET) that the tool list changed, so that it lists the tools
   /// again: <c>notifications/tools/list_changed</c>. Without it a tool a new tools build adds appears only when
   /// the client reconnects.
   /// </summary>
   public void NotifyToolsChanged()
   {
      var streams = _eventStreams.Locked(it => it.ToList());

      const string message = "event: message\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/tools/list_changed\"}\n\n";
      var told = streams.Count(stream => stream.TrySend(message));
      _logger.Info($"Told {told} of {streams.Count} MCP clients with an event stream open that the tool list changed");
   }

   /// <summary>Starts accepting requests on <see cref="Port"/>.</summary>
   public void Start() => _listenerChanges.Locked(() =>
   {
      if(_disposed) throw new ObjectDisposedException(nameof(McpHttpServer));
      StartListening();
   });

   void StartListening()
   {
      var listener = OpenListener();
      _listener = listener;
      new Thread(() => ListenLoop(listener))
      {
         IsBackground = true,
         Name = "DotNetAnalysisAndRefactoringMcp-HttpListener"
      }.Start();
      _logger.Info($"MCP server listening on http://127.0.0.1:{Port}/");
   }

   /// <remarks>
   ///   A failed <see cref="HttpListener.Start"/> can already have disposed the listener. On .NET 10
   ///   <see cref="HttpListener.Close"/> works in both states, while <see cref="HttpListener.Stop"/> then throws.
   /// </remarks>
   HttpListener OpenListener()
   {
      var listener = new HttpListener();
      try
      {
         listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
         listener.Start();
         return listener;
      }
      catch
      {
         listener.Close();
         throw;
      }
   }

   /// <summary>Closes the listener permanently, including when a restart is queued.</summary>
   public void Dispose()
   {
      _listenerChanges.Locked(() => _disposed = true);
      _listener?.Close();
   }

   /// <inheritdoc cref="Dispose"/>
   public void Stop() => Dispose();

   bool IsCurrent(HttpListener listener) => !_disposed && listener == _listener;

   /// <inheritdoc cref="IMcpServer.Restart"/>
   public void Restart()
   {
      ThreadPool.QueueUserWorkItem(_ =>
      {
         try
         {
            _listenerChanges.Locked(() =>
            {
               if(_disposed) return;
               var previous = _listener;
               _listener = null;
               previous?.Close();
               StartListening();
            });
         }
#pragma warning disable CA1031 //review: the queued restart has no waiting caller. It reports failure to the log and the watchdog retries.
         catch(Exception ex)
         {
            ToolFailure.Logged(ex, "restarting the MCP HTTP listener");
         }
#pragma warning restore CA1031
      });
   }

   /// <summary>The solutions of this Rider.</summary>
   List<McpServerComponent> LocalSolutions() => _registrations.Locked(it => it.Solutions.Values.ToList());

   /// <summary>
   ///   Registers <paramref name="solution"/> with the primary, or deregisters it, through the current tools build.
   ///   Its failure is logged: the primary may have gone, which the watchdog's takeover handles, and until then the
   ///   primary lacks this solution.
   /// </summary>
   void WithThePrimary(McpServerComponent solution, string doing, Action<ToolsLease, IMcpServer, IMcpSolution> action)
   {
      try
      {
         using var lease = _swappableTools.Lease();
         action(lease, new LeasedServer(this, lease), solution.For(lease));
      }
#pragma warning disable CA1031 //review: this logs a failed registration or deregistration for Rider's solution callbacks and the tools swap notification.
      catch(Exception exception)
      {
         ToolFailure.Logged(exception, $"{doing} the primary MCP server on port {PrimaryPort}");
      }
#pragma warning restore CA1031
   }

   /// <summary>Accepts only on its own listener. A restart has a listener and a thread of its own.</summary>
   void ListenLoop(HttpListener listener)
   {
      int consecutiveErrors = 0;

      while(IsCurrent(listener))
      {
         try
         {
            var context = listener.GetContext();
            consecutiveErrors = 0;
            ThreadPool.QueueUserWorkItem(_ => HandleRequest(context));
         }
         catch(HttpListenerException) when(!IsCurrent(listener))
         {
            break;
         }
         catch(ObjectDisposedException) when(!IsCurrent(listener))
         {
            break;
         }
#pragma warning disable CA1031 //review: the accepting thread logs each failure, then retries or replaces the listener. An escape would end Rider's backend.
         catch(Exception ex)
         {
            consecutiveErrors++;
            ToolFailure.Logged(ex, $"accepting an HTTP connection ({consecutiveErrors} failures in a row)");

            if(consecutiveErrors >= 3)
            {
               _logger.Warn("HttpListener appears broken — attempting in-place recovery");
               if(TryRecoverListener(listener) is { } recovered)
               {
                  listener = recovered;
                  consecutiveErrors = 0;
               } else
               {
                  // Back off before retrying to avoid tight spin
                  Thread.Sleep(5000);
               }
            } else
            {
               // Brief pause to avoid tight spin on transient errors
               Thread.Sleep(200);
            }
         }
#pragma warning restore CA1031
      }
   }

   /// <summary>
   /// Tries to replace the listener on the accepting thread after consecutive failures.
   /// Gives way to a restart or shutdown during the wait.
   /// </summary>
   HttpListener TryRecoverListener(HttpListener failed)
   {
      try
      {
         failed.Close();
         Thread.Sleep(500);
         return _listenerChanges.Locked(() =>
         {
            if(!IsCurrent(failed)) return null;
            _listener = OpenListener();
            _logger.Info($"HttpListener recovered on port {Port}");
            return _listener;
         });
      }
#pragma warning disable CA1031 //review: recovery runs inside the accepting thread's error handler. It logs its own failure and tells the loop to back off.
      catch(Exception ex)
      {
         ToolFailure.Logged(ex, "recovering the HttpListener");
         return null;
      }
#pragma warning restore CA1031
   }

   void HandleRequest(HttpListenerContext context)
   {
      try
      {
         // CORS headers — support GET, POST, DELETE for Streamable HTTP transport
         context.Response.Headers.Add("Access-Control-Allow-Origin", "*");
         context.Response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, DELETE, OPTIONS");
         context.Response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Accept, Mcp-Session-Id");
         context.Response.Headers.Add("Access-Control-Expose-Headers", "Mcp-Session-Id");

         if(context.Request.HttpMethod == "OPTIONS")
         {
            context.Response.StatusCode = 204;
            context.Response.Close();
            return;
         }

         // Validate session ID if the client provides one — reject mismatches with 404 per spec
         var clientSessionId = context.Request.Headers["Mcp-Session-Id"];
         if(clientSessionId != null && clientSessionId != _sessionId)
         {
            context.Response.StatusCode = 404;
            context.Response.Close();
            return;
         }

         // Attach session ID to all non-OPTIONS responses
         context.Response.Headers.Add("Mcp-Session-Id", _sessionId);

         switch(context.Request.HttpMethod)
         {
            case "POST":
               HandlePost(context);
               break;
            case "GET" when context.Request.Url.AbsolutePath.TrimEnd('/') == "/health":
               AnswerJson(context, Health());
               break;
            case "GET":
               HandleGetSse(context);
               break;
            case "DELETE":
               HandleDeleteSession(context);
               break;
            default:
               context.Response.StatusCode = 405;
               context.Response.Headers.Add("Allow", "GET, POST, DELETE, OPTIONS");
               context.Response.Close();
               break;
         }
      }
#pragma warning disable CA1031 //review: the request's pool thread reports failures to the log and answers HTTP 500 when the connection permits it.
      catch(Exception ex)
      {
         ToolFailure.Logged(ex, "an MCP request");
         AnswerServerError(context, ex);
      }
#pragma warning restore CA1031
   }

   void AnswerServerError(HttpListenerContext context, Exception failure)
   {
      try
      {
         context.Response.StatusCode = 500;
         context.Response.Close();
      }
#pragma warning disable CA1031 //review: only the log can report a failed error response. An escape from the request's error handler ends Rider's backend.
      catch(Exception answering)
      {
         _logger.Verbose($"Couldn't answer 500 after '{failure.Message}': {answering.Message}");
      }
#pragma warning restore CA1031
   }

   /// <summary>A JSON-RPC request, which the tools build answers; a notification gets 202 and no answer.</summary>
   void HandlePost(HttpListenerContext context)
   {
      string body;
      using(var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
      {
         body = reader.ReadToEnd();
      }

      if(Answer(body) is {} answer)
      {
         AnswerJson(context, answer);
         return;
      }

      context.Response.StatusCode = 202;
      context.Response.Close();
   }

   /// <summary>
   ///   The tools build's answer to the JSON-RPC request <paramref name="body"/>. When it fails, as when no tools build
   ///   loads, the answer is a JSON-RPC error that says why, which a client shows, where a 500 would say nothing.
   /// </summary>
   string Answer(string body)
   {
      try
      {
         using var lease = _swappableTools.Lease();
         return lease.Answer(new LeasedServer(this, lease), body);
      }
#pragma warning disable CA1031 //review: a failure in the tools build becomes the request's JSON-RPC error and goes to the log, also for notifications.
      catch(Exception exception)
      {
         var id = JObject.Parse(body)["id"];
         var failure = ToolFailure.Logged(exception, "an MCP request");
         if(id is null or { Type: JTokenType.Null }) return null;

         return new JObject
                {
                   ["jsonrpc"] = "2.0",
                   ["id"] = id,
                   ["error"] = new JObject { ["code"] = -32603, ["message"] = failure }
                }.ToString(Formatting.None);
      }
#pragma warning restore CA1031
   }

   /// <summary>
   ///   <c>GET /health</c>, a plain-JSON readiness check that answers without MCP, from the tools build. When it fails,
   ///   as when no tools build loads, it lists no solutions, and says why and what the tools builds' swapping reports.
   /// </summary>
   string Health()
   {
      try
      {
         using var lease = _swappableTools.Lease();
         return lease.Health(new LeasedServer(this, lease));
      }
#pragma warning disable CA1031 //review: the health endpoint reports the failure as healthFailed alongside the tools build status and logs it.
      catch(Exception exception)
      {
         return new JObject
                {
                   ["solutions"] = new JArray(),
                   ["indexing"] = false,
                   ["pendingDiskChanges"] = 0,
                   ["healthFailed"] = ToolFailure.Logged(exception, "the health report"),
                   ["tools"] = _swappableTools.Status()
                }.ToString(Formatting.None);
      }
#pragma warning restore CA1031
   }

   static void AnswerJson(HttpListenerContext context, string json)
   {
      var bytes = Encoding.UTF8.GetBytes(json);
      context.Response.ContentType = "application/json";
      context.Response.ContentLength64 = bytes.Length;
      context.Response.OutputStream.Write(bytes, 0, bytes.Length);
      context.Response.Close();
   }

   /// <summary>
   /// Streamable HTTP: GET opens an SSE stream for server-to-client notifications, which
   /// <see cref="NotifyToolsChanged"/> writes to. Kept alive with a comment every 15 seconds.
   /// </summary>
   void HandleGetSse(HttpListenerContext context)
   {
      context.Response.ContentType = "text/event-stream";
      context.Response.Headers.Add("Cache-Control", "no-cache");
      context.Response.StatusCode = 200;

      ServerEventStream stream = null;
      try
      {
         using(var writer = new StreamWriter(context.Response.OutputStream, new UTF8Encoding(false)))
         {
            writer.AutoFlush = true;
            stream = new ServerEventStream(writer);

            // Initial SSE comment to confirm the connection is established
            if(!stream.TrySend(": connected\n\n"))
               return;

            _eventStreams.Locked(it => it.Add(stream));

            // Keep-alive loop until server stops or client disconnects
            while(!_disposed && _listener != null)
            {
               Thread.Sleep(15000);
               if(!stream.TrySend(": keepalive\n\n"))
                  break; // Client disconnected
            }
         }
      }
      catch(Exception exception) when(exception is HttpListenerException or ObjectDisposedException)
      {
         _logger.Verbose($"An MCP event stream ended: {exception.Message}");
      }
      finally
      {
         if(stream != null)
            _eventStreams.Locked(it => it.Remove(stream));
         context.Response.Close();
      }
   }

   /// <summary>
   /// Streamable HTTP: DELETE terminates the session.
   /// We don't track per-session state, so just acknowledge.
   /// </summary>
   static void HandleDeleteSession(HttpListenerContext context)
   {
      context.Response.StatusCode = 200;
      context.Response.Close();
   }

   /// <summary>The server as one request on a <see cref="ToolsLease"/>'s tools build sees it: the registrations as they were when it came.</summary>
   sealed class LeasedServer : IMcpServer
   {
      readonly McpHttpServer _server;

      public LeasedServer(McpHttpServer server, ToolsLease lease)
      {
         _server = server;
         (Solutions, Peers) = server._registrations.Locked(it => ((IReadOnlyList<IMcpSolution>)it.Solutions.Values.Select(solution => solution.For(lease)).ToList(),
                                                                  (IReadOnlyList<PeerRegistration>)it.Peers.Values.ToList()));
      }

      public int Port => _server.Port;

      public int PrimaryPort => _server.PrimaryPort;

      public bool IsPrimary => _server.IsPrimary;

      public IReadOnlyList<IMcpSolution> Solutions { get; }

      public IReadOnlyList<PeerRegistration> Peers { get; }

      public JObject ToolsBuilds => _server._swappableTools.Status();

      public void RegisterPeer(PeerRegistration peer) => _server._registrations.Locked(it => it.Peers[peer.SolutionPath] = peer);

      public void DeregisterPeer(string solutionPath) => _server._registrations.Locked(it => it.Peers.Remove(solutionPath));

      public void RemovePeersOn(int port) =>
         _server._registrations.Locked(it =>
         {
            foreach(var path in it.Peers.Values.Where(peer => peer.Port == port).Select(peer => peer.SolutionPath).ToList())
               it.Peers.Remove(path);
         });

      public void NotifyToolsChanged() => _server.NotifyToolsChanged();

      public void Restart() => _server.Restart();
   }

   /// <summary>The solutions the server routes calls to: this Rider's, and the peers' that registered with it.</summary>
   sealed class Registrations
   {
      /// <summary>This Rider's solutions, by their file paths.</summary>
      public readonly Dictionary<string, McpServerComponent> Solutions = new();

      /// <summary>The peers' solutions, by their file paths.</summary>
      public readonly Dictionary<string, PeerRegistration> Peers = new();
   }
}

/// <summary>
/// An open event stream to a client. Writes come from its own keep-alive loop and from notifications, so they take
/// turns.
/// </summary>
sealed class ServerEventStream
{
   readonly IThreadShared<StreamWriter> _writer;

   public ServerEventStream(StreamWriter writer) => _writer = ThreadShared.New(writer);

   /// <summary>False when the client has gone, which fails the write in one of these ways.</summary>
   public bool TrySend(string text) =>
      _writer.Locked(writer =>
      {
         try
         {
            writer.Write(text);
            return true;
         }
         catch(Exception exception) when(exception is IOException or HttpListenerException or ObjectDisposedException)
         {
            return false;
         }
      });
}
