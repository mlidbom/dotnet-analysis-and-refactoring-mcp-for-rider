using System.Collections.Concurrent;
using System.Net;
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
abstract class AStandInRider(int port) : IAsyncDisposable
{
   readonly ConcurrentQueue<JObject> _metaOfTheCalls = new();
   readonly ConcurrentDictionary<string, TaskCompletionSource<JObject>> _heldAnswers = new();
   WebApplication? _server;

   public int Port { get; } = port;

   /// <summary>Its tools, as it answers <c>tools/list</c>.</summary>
   public JArray Tools { get; set; } = [];

   /// <summary>The <c>_meta</c> of each tool call the primary sent it, in order: an empty one for a call with none.</summary>
   public JObject[] MetaOfTheCalls => [.._metaOfTheCalls];

   /// <summary>
   ///   Holds its answer to the next call of <paramref name="tool"/> until <see cref="AnswersTheHeldCall"/>, as a Rider
   ///   still applying an edit does.
   /// </summary>
   public void HoldsItsAnswerTo(string tool) => _heldAnswers[tool] = new TaskCompletionSource<JObject>(TaskCreationOptions.RunContinuationsAsynchronously);

   /// <summary>
   ///   Answers the held call of <paramref name="tool"/> with <paramref name="text"/>, as an error if <paramref name="isError"/>,
   ///   with <paramref name="meta"/> as its result's <c>_meta</c>, as the tools' answer to an edit left unfinished has one.
   /// </summary>
   public void AnswersTheHeldCall(string tool, string text, bool isError, JObject? meta = null)
   {
      var result = new JObject { ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }), ["isError"] = isError };
      if(meta != null) result["_meta"] = meta;
      _heldAnswers.TryRemove(tool, out var held);
      held!.SetResult(result);
   }

   /// <summary>
   ///   Answers every call it still holds, so that the primary, which waits for its calls as it stops, can stop. An HTTP
   ///   error would leave the primary unsure whether the call goes on in Rider, and waiting two minutes more.
   /// </summary>
   public void AnswersItsHeldCalls()
   {
      foreach(var tool in _heldAnswers.Keys)
         if(_heldAnswers.ContainsKey(tool)) AnswersTheHeldCall(tool, $"The stand-in answered {tool} as the specification ended.", isError: false);
   }

   /// <summary>Its rows of the solutions it has open, as its <c>/health</c> lists them.</summary>
   protected abstract IEnumerable<JObject> HealthRows();

   /// <summary>The text it answers a call to <paramref name="tool"/> with.</summary>
   protected abstract string Answer(string tool, JObject arguments);

   public async Task Listen()
   {
      if(_server != null) return;
      var builder = WebApplication.CreateSlimBuilder();
      builder.WebHost.ConfigureKestrel(it => it.Listen(IPAddress.Loopback, Port));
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
         var result = _heldAnswers.TryGetValue(tool, out var held)
                         ? await held.Task
                         : new JObject
                         {
                            ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = Answer(tool, call["params"]!["arguments"] as JObject ?? []) }),
                            ["isError"] = false
                         };
         return Json(new JObject { ["jsonrpc"] = "2.0", ["id"] = call["id"], ["result"] = result });
      });
      await server.StartAsync();
      _server = server;
   }

   public async Task StopListening()
   {
      if(_server == null) return;
      await _server.StopAsync();
      await _server.DisposeAsync();
      _server = null;
   }

   public ValueTask DisposeAsync() => new(StopListening());

   static IResult Json(JObject body) => Results.Text(body.ToString(), "application/json");
}
