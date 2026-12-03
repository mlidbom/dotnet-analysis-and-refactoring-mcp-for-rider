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
   WebApplication? _server;

   public int Port { get; } = port;

   /// <summary>Its tools, as it answers <c>tools/list</c>.</summary>
   public JArray Tools { get; set; } = [];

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
         var result = (string?)call["method"] == "tools/list"
                         ? new JObject { ["tools"] = Tools.DeepClone() }
                         : new JObject
                         {
                            ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = Answer((string)call["params"]!["name"]!, call["params"]!["arguments"] as JObject ?? []) }),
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
