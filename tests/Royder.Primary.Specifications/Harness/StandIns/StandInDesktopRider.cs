using System.Collections.Concurrent;
using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   A stand-in for Magnus's desktop Riders, at the port the primary's settings name for them (<c>desktopPort</c>). It
///   listens only once a specification has it open a solution, as no desktop Rider runs until then.
/// </summary>
sealed class StandInDesktopRider() : AStandInRider(StandInPort.ForDesktopRiders)
{
   readonly ConcurrentDictionary<string, JObject> _rows = new(StringComparer.OrdinalIgnoreCase);

   /// <summary>Has the desktop Riders open <paramref name="solution"/>, which their health lists as <paramref name="row"/> adds to its path.</summary>
   public Task Opens(string solution, JObject? row = null)
   {
      var listed = row ?? new JObject { ["indexing"] = false };
      listed["path"] = solution;
      _rows[solution] = listed;
      return Listen();
   }

   protected override IEnumerable<JObject> HealthRows() => _rows.Values.Select(it => (JObject)it.DeepClone());

   protected override string Answer(string tool, JObject arguments) =>
      tool == "list_solutions"
         ? new JObject
         {
            ["solutionCount"] = _rows.Count,
            ["solutions"] = new JArray(_rows.Keys.Select(it => new JObject { ["name"] = Path.GetFileNameWithoutExtension(it), ["path"] = it, ["toolCount"] = 25 }))
         }.ToString()
         : $"The desktop Rider answered {tool} for {arguments["solutionName"]}";
}
