using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   A stand-in Rider's Royder server at a loopback port: of all its solutions, as the desktop Riders' port answers for
///   them, or of one, as a backend of the private Rider serves its worktree's.
/// </summary>
sealed class StandInServer : IAsyncDisposable
{
   readonly Socket _socket;
   readonly WebApplication _server;

   StandInServer(Socket socket, WebApplication server)
   {
      _socket = socket;
      _server = server;
   }

   public int Port => ((IPEndPoint)_socket.LocalEndPoint!).Port;

   /// <summary>A server listening on <paramref name="socket"/>, which answers as <paramref name="rider"/> does for <paramref name="solution"/>, or for all its solutions.</summary>
   public static async Task<StandInServer> Serving(AStandInRider rider, Socket socket, string? solution = null)
   {
      var builder = WebApplication.CreateSlimBuilder();
      builder.WebHost.UseSockets(it => it.CreateBoundListenSocket = _ => socket);
      builder.WebHost.ConfigureKestrel(it => it.Listen((IPEndPoint)socket.LocalEndPoint!));
      builder.Logging.ClearProviders();
      var server = builder.Build();
      server.MapGet("/health", () => Json(rider.Health(solution)));
      server.MapPost("/", async (HttpContext context) =>
      {
         var call = JObject.Parse(await new StreamReader(context.Request.Body).ReadToEndAsync());
         if(await rider.AnswerTo(call, solution, context.RequestAborted) is { } answer) return Json(answer);
         context.Abort();
         return Results.Empty;
      });
      await server.StartAsync();
      return new StandInServer(socket, server);
   }

   /// <summary>Stops at once, as a backend's server does as the backend ends: a call it still holds loses its connection.</summary>
   public async ValueTask DisposeAsync()
   {
      using var socket = _socket;
      await using var server = _server;
      await server.StopAsync(new CancellationToken(canceled: true));
   }

   static IResult Json(JObject body) => Results.Text(body.ToString(), "application/json");
}
