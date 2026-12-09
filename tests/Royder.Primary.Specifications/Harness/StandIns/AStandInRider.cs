using System.Collections.Concurrent;
using Compze.Internals.SystemCE;
using Newtonsoft.Json.Linq;

namespace Royder.Primary.Specifications.Harness.StandIns;

/// <summary>
///   A stand-in for a Rider's Royder servers, Royder's plugin in its backends: what they answer to <c>GET /health</c> and
///   the JSON-RPC methods the primary sends, as a specification has it. A <see cref="StandInServer"/> serves it at a
///   loopback port, for all its solutions or for one.
/// </summary>
abstract class AStandInRider
{
   readonly ConcurrentQueue<JObject> _metaOfTheCalls = new();
   readonly ConcurrentDictionary<string, HeldToolCall> _heldCalls = new();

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

   /// <summary>Cuts the connection of the held call of <paramref name="tool"/>, unanswered, as a server whose listener fails does.</summary>
   public void CutsTheConnectionOfTheHeldCall(string tool) => _heldCalls[tool].Cut();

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

   /// <summary>Its <c>/health</c>, from a server of <paramref name="solution"/> alone, or of all its solutions for null.</summary>
   internal JObject Health(string? solution) =>
      new() { ["solutions"] = new JArray(HealthRows().Where(it => solution == null || PathsAreSame((string?)it["path"], solution))) };

   /// <summary>
   ///   Its answer to the JSON-RPC request <paramref name="call"/>, from a server of <paramref name="solution"/> alone, or
   ///   of all its solutions for null: null when it cuts the connection instead.
   /// </summary>
   internal async Task<JObject?> AnswerTo(JObject call, string? solution, CancellationToken connectionCut)
   {
      if((string?)call["method"] == "tools/list")
         return new JObject { ["jsonrpc"] = "2.0", ["id"] = call["id"], ["result"] = new JObject { ["tools"] = Tools.DeepClone() } };
      var tool = (string)call["params"]!["name"]!;
      var arguments = call["params"]!["arguments"] as JObject ?? [];
      _metaOfTheCalls.Enqueue(call["params"]!["_meta"] as JObject ?? []);
      var result = solution != null && !PathsAreSame((string?)arguments["solutionName"], solution)
                      ? ToolResult($"Solution '{arguments["solutionName"]}' not found. Available solutions: '{solution}'", isError: true)
                      : _heldCalls.TryGetValue(tool, out var held) && held.TryReceive()
                         ? await held.ReleasedAnswer.WaitAsync(connectionCut)
                         : ToolResult(Answer(tool, arguments), isError: false);
      return result == null ? null : new JObject { ["jsonrpc"] = "2.0", ["id"] = call["id"], ["result"] = result };
   }

   static bool PathsAreSame(string? path, string other) => path.EqualsOrdinalIgnoreCase(other);

   static JObject ToolResult(string text, bool isError) => new()
   {
      ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }), ["isError"] = isError
   };
}
