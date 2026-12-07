using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   A stand-in for Magnus's desktop Riders, at the port the primary's settings name for them (<c>desktopPort</c>), which
///   answers for all their solutions. It listens only once a specification has it open a solution, as no desktop Rider
///   runs until then.
/// </summary>
sealed class StandInDesktopRider : AStandInRider, IAsyncDisposable
{
   readonly ConcurrentDictionary<string, JObject> _rows = new(StringComparer.OrdinalIgnoreCase);
   readonly Lazy<Socket> _socket = new(StandInPort.ForDesktopRiders);
   StandInServer? _server;

   public int Port => ((IPEndPoint)_socket.Value.LocalEndPoint!).Port;

   /// <summary>Has the desktop Riders open <paramref name="solution"/>, which their health lists as <paramref name="row"/> adds to its path.</summary>
   public Task Opens(string solution, JObject? row = null)
   {
      var listed = row ?? new JObject { ["indexing"] = false };
      listed["path"] = solution;
      _rows[solution] = listed;
      return Listen();
   }

   public async Task Listen() => _server ??= await StandInServer.Serving(this, _socket.Value);

   protected override IEnumerable<JObject> HealthRows() => _rows.Values.Select(it => (JObject)it.DeepClone());

   protected override string Answer(string tool, JObject arguments) =>
      tool == "list_solutions"
         ? new JObject
         {
            ["solutionCount"] = _rows.Count,
            ["solutions"] = new JArray(_rows.Keys.Select(it => new JObject { ["name"] = Path.GetFileNameWithoutExtension(it), ["path"] = it, ["toolCount"] = 25 }))
         }.ToString()
         : $"The desktop Rider answered {tool} for {arguments["solutionName"]}";

   public async ValueTask DisposeAsync()
   {
      if(_server != null) await _server.DisposeAsync();
      else if(_socket.IsValueCreated) _socket.Value.Dispose();
   }
}
