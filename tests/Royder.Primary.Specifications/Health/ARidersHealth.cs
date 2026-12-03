using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Health;

/// <summary>A Rider's own answer to <c>GET /health</c>, as the primary reads it, made up by a specification.</summary>
static class ARidersHealth
{
   /// <summary>A Rider's health that lists <paramref name="solutions"/>, a row each.</summary>
   public static JObject Listing(params JObject[] solutions) => new() { ["solutions"] = new JArray(solutions) };
}
