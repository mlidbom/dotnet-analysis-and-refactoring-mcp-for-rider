using Newtonsoft.Json.Linq;

namespace Royder.Primary.Transport;

/// <summary>
///   The primary's answer to <c>GET /health</c>: the solutions open in the desktop Riders and in the private Rider, one
///   row each, with what they are doing, such as indexing, and the worktrees the private Rider is still opening.
/// </summary>
/// <remarks>
///   Each row's <c>openIn</c> says which Rider has the solution open: <c>desktopRider</c>, Magnus's own, which
///   <c>close_worktree</c> refuses to close, or <c>privateRider</c>, where Royder opened it for an agent and closes it.
///   The hub's review of a worktree for removal reads it (2026-11-29): before it, the review said the removal would
///   have Royder close a solution open in his Rider, and the removal's close was refused.
/// </remarks>
/// <param name="desktopRiders">The desktop Riders' own health, from the port they share: null while none listens.</param>
/// <param name="privateRiderRows">The private Rider's rows, each from the backend of a worktree it has open.</param>
/// <param name="openingWorktrees">The roots of the worktrees the private Rider is opening.</param>
sealed class PrimaryHealth(JObject? desktopRiders, JObject[] privateRiderRows, string[] openingWorktrees)
{
   /// <summary>
   ///   A row for each solution, the desktop Riders' first. A solution both list, by its path in any case, is listed once,
   ///   as the desktop Rider's.
   /// </summary>
   public JArray Solutions { get; } = new(RowsOpenIn("desktopRider", desktopRiders?["solutions"]?.OfType<JObject>() ?? [])
                                             .Concat(RowsOpenIn("privateRider", privateRiderRows))
                                             .DistinctBy(it => (string?)it["path"], StringComparer.OrdinalIgnoreCase));

   public JObject Json => new()
   {
      // The install script asks it which process serves the port: Windows' TCP table names the one that bound it first.
      ["primary"] = new JObject { ["processId"] = Environment.ProcessId },
      ["solutions"] = Solutions, ["openingWorktrees"] = new JArray(openingWorktrees),
      ["indexing"] = openingWorktrees.Length > 0 || Solutions.Any(it => (bool?)it["indexing"] != false || it["healthFailed"] != null),
      ["pendingDiskChanges"] = Solutions.Sum(it => (int?)it["pendingDiskChanges"] ?? 0)
   };

   static IEnumerable<JObject> RowsOpenIn(string rider, IEnumerable<JObject> rows)
   {
      foreach(var row in rows)
      {
         row["openIn"] = rider;
         yield return row;
      }
   }
}
