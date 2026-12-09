using System.Globalization;
using Microsoft.AspNetCore.Connections;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Royder.Primary;
using Royder.Primary.Transport;
using Royder.Primary.Worktrees;
using Compze.Threading.Tasks;

using var http = PrimaryServices.RiderClient();
if(args is ["capture-catalog", var port, var build, var file])
{
   await ToolCatalog.Capture(new RiderEndpoint(http, int.Parse(port, CultureInfo.InvariantCulture)), build, file, CancellationToken.None).caf();
   return 0;
}
if(args is ["stop", var stopSettings])
{
   await PrimaryControlPipe.Stop(PrimarySettings.Read(stopSettings).Port).caf();
   return 0;
}
if(args is ["remove-worktree", var config, var path])
{
   var options = PrimarySettings.Read(config);
   await PrimaryControlPipe.Remove(options.Port, path).caf();
   Console.WriteLine("Worktree removed.");
   return 0;
}
if(args is ["prepare-catalog", var optionsFile, var solution])
{
   using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
   await PrepareCatalog.Run(PrimarySettings.Read(optionsFile), http, solution, timeout.Token).caf();
   return 0;
}
if(args is not ["serve", var settingsFile])
{
   await Console.Error.WriteLineAsync("Royder.Primary serve <settings.json>\nRoyder.Primary stop <settings.json>\nRoyder.Primary prepare-catalog <settings.json> <trusted solution>\nRoyder.Primary capture-catalog <Rider port> <tools build> <catalog.json>\nRoyder.Primary remove-worktree <settings.json> <linked worktree root>").caf();
   return 2;
}

var settings = PrimarySettings.Read(settingsFile);
using var owner = WorktreeJournal.OwnProfile(settings.Rider.ProfileDirectory);
var host = WebApplication.CreateSlimBuilder();
host.Services.AddPrimary(settings, http);
var publicPort = await PublicPort.Open(settings.Port).caf();
host.WebHost.ConfigureKestrel(server => server.Listen(new PublicEndPoint(publicPort.Address)));
host.Services.AddSingleton(publicPort);
host.Services.AddSingleton(publicPort.Predecessor);
host.Services.AddSingleton<IConnectionListenerFactory, PublicPortListener>();
host.Services.AddHostedService<PrimaryControlPipe>();
// Without a time, what happened when had to be worked out from the private Rider's own logs (2026-11-24).
host.Logging.AddSimpleConsole(it => it.TimestampFormat = "yyyy-MM-dd HH:mm:ss.fff ");
host.Services.Configure<HostOptions>(it => it.ShutdownTimeout = TimeSpan.FromMinutes(3));

var app = host.Build();
await using var appDisposal = app.caf();
if(publicPort.Predecessor.ProcessId is { } predecessor) app.Logger.LogInformation("Took over the public port from the primary in process {Predecessor}.", predecessor);
app.Use(async (context, next) =>
{
   // Loopback clients may start local processes. Reject browser requests from foreign origins and DNS rebinding.
   var request = context.Request;
   if(request.Host.Host is not ("127.0.0.1" or "localhost") ||
      request.Headers.Origin.Count > 0 && request.Headers.Origin != $"http://{request.Host}")
   {
      context.Response.StatusCode = 403;
      return;
   }
   if(request.Headers.TryGetValue("Mcp-Session-Id", out var clientSession) && clientSession != publicPort.Session)
   {
      context.Response.StatusCode = 404;
      return;
   }
   context.Response.Headers["Mcp-Session-Id"] = publicPort.Session;
   // The client's next request opens a connection that the successor accepts.
   if(publicPort.HasBeenHandedOver) context.Response.Headers.Connection = "close";
   await next(context).caf();
});
app.MapGet("/health", async (PrimaryRequests requests, CancellationToken cancel) => Json((await requests.Health(cancel).caf()).Json));
app.MapGet("/", (HttpResponse response, ToolCatalogEvents events, CancellationToken cancel) => events.Stream(response, cancel));
app.MapDelete("/", () => Results.NoContent());
app.MapPost("/", async (HttpRequest httpRequest, PrimaryRequests requests, CancellationToken cancel) =>
{
   if(!httpRequest.HasJsonContentType()) return Results.StatusCode(415);
   JObject payload;
   try { payload = JObject.Parse(await new StreamReader(httpRequest.Body).ReadToEndAsync(cancel).caf()); }
   catch(JsonReaderException) { return Json(Rpc.Error(null, -32700, "Invalid JSON.")); }
   var answer = await requests.Answer(payload, cancel).caf();
   return answer == null ? Results.Accepted() : Json(answer);
});
await app.RunAsync().caf();
return 0;

static IResult Json(JObject body) => Results.Text(body.ToString(Formatting.None), "application/json");
