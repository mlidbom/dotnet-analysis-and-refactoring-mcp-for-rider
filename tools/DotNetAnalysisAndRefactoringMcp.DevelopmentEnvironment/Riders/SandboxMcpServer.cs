using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>The plugin's MCP server in the sandbox Rider, called as an MCP client calls it: JSON-RPC over HTTP.</summary>
public sealed class SandboxMcpServer
{
   static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(2) };

   readonly Uri _address;
   int _lastRequestId;

   public SandboxMcpServer(int port) => _address = new Uri($"http://127.0.0.1:{port}/");

   /// <summary>
   ///   What the <c>/health</c> endpoint says about the tools build that serves <paramref name="solution"/>: its name as
   ///   <c>build</c>, and the names of the builds swapped out that are <c>beingFreed</c> or <c>notFreed</c>.
   /// </summary>
   public JsonElement ToolsOf(string solution) =>
      Health().GetProperty("solutions").EnumerateArray()
              .Single(it => string.Equals(it.GetProperty("path").GetString(), solution, StringComparison.OrdinalIgnoreCase))
              .GetProperty("tools");

   /// <summary>What the <c>/health</c> endpoint answers: the open solutions, whether any is indexing, the tools builds.</summary>
   public JsonElement Health()
   {
      using var health = JsonDocument.Parse(Client.GetStringAsync(new Uri(_address, "health")).GetAwaiter().GetResult());
      return health.RootElement.Clone();
   }

   /// <summary>
   ///   Makes <paramref name="change"/> to files on disk, and returns once the plugin's file watcher has reported it:
   ///   once <c>/health</c>'s <c>pendingDiskChanges</c> has risen. The change must be to a file no call has yet to take
   ///   a change of, or the count doesn't rise.
   /// </summary>
   /// <remarks>
   ///   A call sees a change it doesn't name only once the watcher has reported it: 1 to 12 ms after it, measured on an
   ///   idle machine, and 33 to 247 ms with the sandbox's Rider sharing two cores with four busy processes
   ///   (<c>tests/live_deletion_under_load.py</c>, 2026-11-26). An agent's next call comes seconds after its change;
   ///   a specification's, within a millisecond, and so it failed under load until 2026-11-26.
   /// </remarks>
   public void ChangeOnDiskAndWaitForTheFileWatcher(Action change)
   {
      var before = PendingDiskChanges();
      change();
      var reported = Stopwatch.StartNew();
      while(PendingDiskChanges() <= before)
      {
         if(reported.Elapsed > TimeSpan.FromSeconds(30))
            throw new TimeoutException("The plugin's file watcher hadn't reported the change after 30 s");
         Thread.Sleep(5);
      }

      int PendingDiskChanges() => Health().GetProperty("pendingDiskChanges").GetInt32();
   }

   /// <summary>
   ///   Returns once Rider has taken in what changed on disk: <c>/health</c> has said for 3 s that it isn't indexing and
   ///   that no change is pending. A change is pending until a call takes it in, so <paramref name="aFile"/> of the
   ///   solution is read once a second while one is.
   /// </summary>
   public void WaitUntilRiderHasTakenInTheChangesOnDisk(string aFile, TimeSpan within)
   {
      var waiting = Stopwatch.StartNew();
      var quietSince = (TimeSpan?)null;
      var nextRead = TimeSpan.Zero;
      while(waiting.Elapsed < within)
      {
         var health = Health();
         var pending = health.GetProperty("pendingDiskChanges").GetInt32();
         if(pending > 0 && waiting.Elapsed >= nextRead)
         {
            CallTool("list_symbols_in_file", new { filePath = aFile });
            nextRead = waiting.Elapsed + TimeSpan.FromSeconds(1);
         }

         if(pending > 0 || health.GetProperty("indexing").GetBoolean())
            quietSince = null;
         else if((quietSince ??= waiting.Elapsed) <= waiting.Elapsed - TimeSpan.FromSeconds(3))
            return;
         Thread.Sleep(250);
      }

      throw new TimeoutException($"Rider hadn't taken in the changes on disk after {within.TotalSeconds:0} s: /health says {Health()}");
   }

   /// <summary>What <c>internal/status</c> answers, the request the Riders' servers and the standalone primary send each other.</summary>
   public JsonElement Status() => Send("internal/status", new JsonObject());

   /// <summary>The result of the <c>initialize</c> request a client sends when it connects, in <paramref name="protocolVersion"/>.</summary>
   public JsonElement Initialize(string protocolVersion = "2025-03-26") =>
      Send("initialize", new JsonObject { ["protocolVersion"] = protocolVersion, ["capabilities"] = new JsonObject() });

   /// <summary>What <c>list_solutions</c> answers: every open solution's name, path, tool count, and the path segment that picks it out.</summary>
   public JsonElement ListSolutions()
   {
      using var listed = JsonDocument.Parse(CallTool("list_solutions", new {}));
      return listed.RootElement.Clone();
   }

   /// <summary>Register a solution with the primary as a peer does when it opens the solution.</summary>
   public void RegisterPeer(string solutionPath, int port) =>
      Send("internal/register", new JsonObject { ["solutionName"] = Path.GetFileNameWithoutExtension(solutionPath),
                                                ["solutionPath"] = solutionPath, ["port"] = port, ["tools"] = new JsonArray() });

   /// <summary>Withdraw a peer's solution from the primary when the specification ends.</summary>
   public void DeregisterPeer(string solutionPath) => Send("internal/deregister", new JsonObject { ["solutionPath"] = solutionPath });

   /// <summary>The path segment <c>list_solutions</c> gives the solution at <paramref name="solutionPath"/>, to name it by.</summary>
   public string UniquePathSegmentOf(string solutionPath) =>
      ListSolutions().GetProperty("solutions").EnumerateArray()
                     .Single(it => string.Equals(it.GetProperty("path").GetString(), solutionPath, StringComparison.OrdinalIgnoreCase))
                     .GetProperty("uniquePathSegment").GetString()!;

   /// <summary>The tools <c>tools/list</c> lists, as their definitions.</summary>
   public IReadOnlyList<JsonElement> ListTools() => Send("tools/list", new JsonObject()).GetProperty("tools").EnumerateArray().ToList();

   /// <summary>An event stream, opened as a client opens one with a GET: what the server sends without being asked.</summary>
   public ServerEvents OpenEventStream() => new(_address);

   /// <summary>Calls <paramref name="tool"/> and returns the text it answers.</summary>
   /// <remarks>
   ///   A tool that can't answer, such as for a symbol that doesn't exist, still answers in text, as
   ///   <c>{"error": ...}</c>: that is upstream's convention. Only a call the server itself rejects throws.
   /// </remarks>
   public string CallTool(string tool, object arguments)
   {
      var (text, isError) = Call(tool, arguments);
      if(isError) throw new InvalidOperationException($"{tool} failed: {text}");
      return text;
   }

   /// <summary>
   ///   Calls <paramref name="tool"/> with <paramref name="meta"/> as the call's <c>_meta</c>, such as the caller's
   ///   deadline, and returns its whole answer: its text, whether it is an error, and its own <c>_meta</c>.
   /// </summary>
   public ToolAnswer CallWithMeta(string tool, object arguments, JsonObject meta)
   {
      var result = Send("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = JsonSerializer.SerializeToNode(arguments), ["_meta"] = meta });
      return new ToolAnswer(string.Join("\n", result.GetProperty("content").EnumerateArray().Select(it => it.GetProperty("text").GetString())),
                            result.TryGetProperty("isError", out var isError) && isError.GetBoolean(),
                            result.TryGetProperty("_meta", out var answersMeta) ? answersMeta : null);
   }

   /// <summary>A tool's answer in its JSON form, which the call's arguments ask for with format: "json", parsed.</summary>
   public JsonNode Json(string tool, object arguments) => JsonNode.Parse(CallTool(tool, arguments))!;

   /// <summary>Calls <paramref name="tool"/> as the server is to refuse, and returns the refusal's text.</summary>
   public string Refusal(string tool, object arguments)
   {
      var (text, isError) = Call(tool, arguments);
      if(!isError) throw new InvalidOperationException($"{tool} answered instead of refusing: {text}");
      return text;
   }

   /// <summary>The JSON-RPC error the server answers <paramref name="method"/> with.</summary>
   public JsonElement Error(string method)
   {
      var answer = Post(Request(method, new JsonObject()));
      if(!answer.TryGetProperty("error", out var error)) throw new InvalidOperationException($"The server answered {method}: {answer}");
      return error;
   }

   /// <summary>Sends <paramref name="method"/> as a notification, a request without an id, and returns the HTTP status and body it gets.</summary>
   public (int Status, string Body) Notify(string method)
   {
      var notification = Request(method, new JsonObject());
      notification.Remove("id");
      using var response = Client.PostAsJsonAsync(_address, notification).GetAwaiter().GetResult();
      return ((int)response.StatusCode, response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
   }

   (string Text, bool IsError) Call(string tool, object arguments)
   {
      var result = Send("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = JsonSerializer.SerializeToNode(arguments) });
      var text = string.Join("\n", result.GetProperty("content").EnumerateArray().Select(it => it.GetProperty("text").GetString()));
      return (text, result.TryGetProperty("isError", out var isError) && isError.GetBoolean());
   }

   JsonElement Send(string method, JsonObject parameters)
   {
      var answer = Post(Request(method, parameters));
      if(answer.TryGetProperty("error", out var error)) throw new InvalidOperationException($"The server rejected {method}: {error}");
      return answer.GetProperty("result");
   }

   JsonObject Request(string method, JsonObject parameters) =>
      new()
      {
         ["jsonrpc"] = "2.0",
         ["id"] = Interlocked.Increment(ref _lastRequestId),
         ["method"] = method,
         ["params"] = parameters
      };

   JsonElement Post(JsonObject request)
   {
      using var response = Client.PostAsJsonAsync(_address, request).GetAwaiter().GetResult();
      response.EnsureSuccessStatusCode();
      using var answer = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
      return answer.RootElement.Clone();
   }
}
