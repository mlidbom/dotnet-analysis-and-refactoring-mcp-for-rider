using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   A stand-in for a Rider's MCP server, Royder's plugin in its backend, on a loopback port: it answers <c>GET /health</c>
///   and the JSON-RPC methods the primary sends, as a specification has it.
/// </summary>
abstract class AStandInRider(Func<Socket> reservePort) : IAsyncDisposable
{
   readonly Lazy<Socket> _socket = new(reservePort);
   readonly ConcurrentQueue<JObject> _metaOfTheCalls = new();
   readonly ConcurrentDictionary<string, HeldToolCall> _heldCalls = new();
   WebApplication? _server;

   IPEndPoint EndPoint => (IPEndPoint)_socket.Value.LocalEndPoint!;
   public int Port => EndPoint.Port;

   /// <summary>Its tools, as it answers <c>tools/list</c>.</summary>
   public JArray Tools { get; set; } = [];

   /// <summary>The <c>_meta</c> of each tool call the primary sent it, in order: an empty one for a call with none.</summary>
   public JObject[] MetaOfTheCalls => [.._metaOfTheCalls];

   /// <summary>
   ///   Holds its answer to the next call of <paramref name="tool"/> until <see cref="AnswersTheHeldCall"/>, as a Rider
   ///   still applying an edit does. The returned task completes once the request reaches the stand-in.
   /// </summary>
   public Task HoldsItsAnswerTo(string tool)
   {
      var held = new HeldToolCall();
      _heldCalls[tool] = held;
      return held.Received;
   }

   /// <summary>
   ///   Answers the held call of <paramref name="tool"/> with <paramref name="text"/>, as an error if <paramref name="isError"/>,
   ///   with <paramref name="meta"/> as its result's <c>_meta</c>, as the tools' answer to an edit left unfinished has one.
   /// </summary>
   public void AnswersTheHeldCall(string tool, string text, bool isError, JObject? meta = null)
   {
      var result = ToolResult(text, isError);
      if(meta != null) result["_meta"] = meta;
      _heldCalls[tool].Answer(result);
   }

   /// <summary>
   ///   Answers every call it still holds, so that the primary, which waits for its calls as it stops, can stop. An HTTP
   ///   error would leave the primary unsure whether the call goes on in Rider, and waiting two minutes more.
   /// </summary>
   public void AnswersItsHeldCalls()
   {
      foreach(var (tool, held) in _heldCalls)
         held.AnswerIfStillHeld(ToolResult($"The stand-in answered {tool} as the specification ended.", isError: false));
   }

   /// <summary>Its rows of the solutions it has open, as its <c>/health</c> lists them.</summary>
   protected abstract IEnumerable<JObject> HealthRows();

   /// <summary>The text it answers a call to <paramref name="tool"/> with.</summary>
   protected abstract string Answer(string tool, JObject arguments);

   public async Task Listen()
   {
      if(_server != null) return;
      var builder = WebApplication.CreateSlimBuilder();
      builder.WebHost.UseSockets(it => it.CreateBoundListenSocket = _ => _socket.Value);
      builder.WebHost.ConfigureKestrel(it => it.Listen(EndPoint));
      builder.Logging.ClearProviders();
      var server = builder.Build();
      server.MapGet("/health", () => Json(new JObject { ["solutions"] = new JArray(HealthRows()) }));
      server.MapPost("/", async (HttpRequest request) =>
      {
         var call = JObject.Parse(await new StreamReader(request.Body).ReadToEndAsync());
         if((string?)call["method"] == "tools/list")
            return Json(new JObject { ["jsonrpc"] = "2.0", ["id"] = call["id"], ["result"] = new JObject { ["tools"] = Tools.DeepClone() } });
         var tool = (string)call["params"]!["name"]!;
         _metaOfTheCalls.Enqueue(call["params"]!["_meta"] as JObject ?? []);
         var result = _heldCalls.TryGetValue(tool, out var held) && held.TryReceive()
                         ? await held.ReleasedAnswer
                         : ToolResult(Answer(tool, call["params"]!["arguments"] as JObject ?? []), isError: false);
         return Json(new JObject { ["jsonrpc"] = "2.0", ["id"] = call["id"], ["result"] = result });
      });
      _server = server;
      await server.StartAsync();
   }

   public async ValueTask DisposeAsync()
   {
      using var socket = _socket.IsValueCreated ? _socket.Value : null;
      if(_server == null) return;
      await using var server = _server;
      await server.StopAsync();
   }

   static IResult Json(JObject body) => Results.Text(body.ToString(), "application/json");

   static JObject ToolResult(string text, bool isError) => new()
   {
      ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }), ["isError"] = isError
   };
}
