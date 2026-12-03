using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Health;

/// <summary>A row of the primary's health, as a specification compares it: the solution and which Rider has it open.</summary>
public sealed record ListedSolution(string Path, string OpenIn)
{
   public static ListedSolution[] In(JObject health) =>
      [..health["solutions"]!.Select(it => new ListedSolution((string)it["path"]!, (string)it["openIn"]!))];
}
