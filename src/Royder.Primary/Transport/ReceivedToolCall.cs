using System.Globalization;
using DotNetAnalysisAndRefactoringMcp.Tools;
using Newtonsoft.Json.Linq;

namespace Royder.Primary.Transport;

/// <summary>
///   One <c>tools/call</c> request an MCP client sent the primary: the tool it calls, with its arguments, the deadline by
///   which the primary answers it, and the client's cancellation of it.
/// </summary>
/// <remarks>
///   <see cref="PrimaryRequests"/> routes it to the Rider that has its solution open, and sends it on there as
///   <see cref="RoutedTo"/> gives it.
/// </remarks>
sealed class ReceivedToolCall
{
   /// <summary>
   ///   The least time left of the deadline an edit is sent to Rider with: the tools answer one Rider hasn't begun within
   ///   half of a short time left, and the answer needs time to arrive.
   /// </summary>
   static readonly TimeSpan TheLeastTimeLeftToSendAnEdit = TimeSpan.FromMilliseconds(500);

   /// <summary>The client's <c>_meta</c> of the call, which Rider gets with it.</summary>
   readonly JObject? _clientsMeta;

   /// <summary>
   ///   The call the JSON-RPC request <paramref name="id"/> makes with its <paramref name="parameters"/>, which the primary
   ///   takes up now, to answer within <paramref name="answerWithin"/>, unless the client cancels it first,
   ///   <paramref name="cancel"/>.
   /// </summary>
   public ReceivedToolCall(JToken id, JObject parameters, TimeSpan answerWithin, CancellationToken cancel)
   {
      Deadline = new AnswerDeadline(answerWithin);
      Id = id;
      Tool = (string?)parameters["name"] ?? throw new ArgumentException("A tool name is required.");
      Arguments = parameters["arguments"] as JObject ?? new();
      _clientsMeta = parameters["_meta"] as JObject;
      Cancel = cancel;
   }

   /// <summary>The JSON-RPC id of the request, which its answer carries.</summary>
   public JToken Id { get; }

   /// <summary>The tool called, by its MCP name, such as <c>rename_symbol</c>.</summary>
   public string Tool { get; }

   /// <summary>The arguments the client gave the tool.</summary>
   public JObject Arguments { get; }

   /// <summary>The time by which the primary answers the call, from when it took the call up.</summary>
   public AnswerDeadline Deadline { get; }

   /// <summary>The client's cancellation of the call: it went away.</summary>
   public CancellationToken Cancel { get; }

   /// <summary>
   ///   The call as it is sent to a Rider for <paramref name="solution"/>: with the client's <c>_meta</c>, and the time
   ///   left of the deadline as it is sent, by which the tools cancel an <paramref name="edit"/> Rider hasn't begun.
   /// </summary>
   public JObject RoutedTo(string solution, EditCall? edit)
   {
      if(edit != null && Deadline.Remaining < TheLeastTimeLeftToSendAnEdit)
         throw new InvalidOperationException($"Royder didn't send this edit to Rider, with {Deadline.Remaining.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} of the {Deadline.Within.TotalSeconds:0} seconds "
                                           + "it has to answer left, too little for Rider to say whether it began it. Nothing was changed: send it again.");
      var routed = (JObject)Arguments.DeepClone();
      routed["solutionName"] = solution;
      var meta = _clientsMeta is { } given ? (JObject)given.DeepClone() : new JObject();
      meta.Merge(CallersDeadline.Meta(Deadline.Remaining));
      var call = Rpc.Request("tools/call", new JObject { ["name"] = Tool, ["arguments"] = routed, ["_meta"] = meta });
      call["id"] = Id;
      return call;
   }
}
