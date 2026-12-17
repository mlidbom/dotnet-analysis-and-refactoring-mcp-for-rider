using Compze.SystemCE;
using DotNetAnalysisAndRefactoringMcp.Serving.Routing;
using System.Net.Sockets;
using DotNetAnalysisAndRefactoringMcp.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Royder.Primary.Worktrees;
using Compze.Threading.Tasks;

namespace Royder.Primary.Transport;

/// <summary>Answers MCP discovery without an IDE and dispatches each accepted tool call once to its owning solution.</summary>
sealed class PrimaryRequests(PrimarySettings settings, OrdinaryRiders ordinary, ManagedWorktrees worktrees,
                             PrimaryToolCatalog catalog, ToolCatalog pinned, LateEditOutcomes outcomes, ILogger<PrimaryRequests> log)
{
   /// <summary>
   ///   How long the tools give a call before answering it, whatever its work is still doing: an edit Rider is still
   ///   applying then is answered as such (<see cref="EditCall.StillBeingApplied"/>). The tools' <c>ToolCall.TimeoutSeconds</c>.
   /// </summary>
   /// <remarks>
   ///   refactor: the same 120 seconds as the tools' <c>ToolCall.TimeoutSeconds</c>, written twice. A file both compile in,
   ///   as <see cref="EditCall"/>, should hold it, or the primary should give the tools the timeout too, in the call's
   ///   <c>_meta</c>, as it gives them its deadline. Only the time the deadline's answer names goes by it.
   /// </remarks>
   static readonly TimeSpan HowLongTheToolsGiveACall = TimeSpan.FromSeconds(120);

   /// <summary>How long ending the private Rider takes at most, with finding the files an edit may have written.</summary>
   static readonly TimeSpan HowLongEndingThePrivateRiderTakes = TimeSpan.FromSeconds(20);

   /// <summary>The most of a late outcome's answer that is told: an edit's answer can list hundreds of files.</summary>
   const int LateOutcomeLength = 1500;

   public async Task<JObject?> Answer(JObject request, CancellationToken cancel)
   {
      var id = request["id"];
      if(id == null || id.Type == JTokenType.Null) return null;
      var parameters = request["params"] as JObject ?? new();
      try
      {
         switch((string?)request["method"])
         {
            case "initialize":
               var result = (JObject)pinned.Initialize.DeepClone();
               result["protocolVersion"] = (string?)parameters["protocolVersion"] == "2024-11-05" ? "2024-11-05" : "2025-03-26";
               result["instructions"] = PrimaryToolCatalog.Instructions;
               return Rpc.Result(id, result);
            case "ping": return Rpc.Result(id, new JObject());
            case "tools/list": return Rpc.Result(id, new JObject { ["tools"] = await catalog.Listed(cancel).caf() });
            case "tools/call": return await Call(new ReceivedToolCall(id, parameters, TimeSpan.FromSeconds(settings.AnswerWithinSeconds), cancel)).caf();
            case "internal/status":
               var health = await Health(cancel).caf();
               return Rpc.Result(id, new JObject { ["role"] = "primary", ["port"] = settings.Port, ["solutions"] = health.Solutions });
            default: return Rpc.Error(id, -32601, $"Unknown method '{request["method"]}'.");
         }
      }
      catch(Exception ex) when(!cancel.IsCancellationRequested)
      {
         return (string?)request["method"] == "tools/call" ? Rpc.ToolResult(id, ex.GetBaseException().Message, true) : Rpc.Error(id, -32603, ex.GetBaseException().Message);
      }
   }

   async Task<JObject> Call(ReceivedToolCall call)
   {
      var managementPath = call.Tool is PrimaryToolCatalog.Close or PrimaryToolCatalog.Warm ? AbsoluteSolution((string?)call.Arguments["solutionPath"]) : null;
      var managementTarget = managementPath == null ? null : worktrees.Registration(managementPath);
      var desktop = await ordinary.Solutions(call.Cancel).caf();
      var managed = worktrees.Open.Select(it => new ServingSolution(Path.GetFileNameWithoutExtension(it.SolutionPath), it.SolutionPath,
         pinned.Tools.Count - 1, desktopRiders: null));
      var all = desktop.Concat(managed).DistinctBy(it => it.FilePath, StringComparer.OrdinalIgnoreCase).ToList();
      var routing = new SolutionRouting<ServingSolution>(all);
      if(call.Tool == "list_solutions")
      {
         var listed = routing.Listed();
         listed["hint"] = PrimaryToolCatalog.OpenOnDemand;
         return Rpc.ToolResult(call.Id, listed.ToString(Formatting.Indented));
      }
      if(call.Tool is PrimaryToolCatalog.Warm or PrimaryToolCatalog.Close)
      {
         var path = managementPath ?? throw new ArgumentException("Expected an absolute solutionPath.");
         if(desktop.FirstOrDefault(it => RegisteredWorktree.SamePath(it.FilePath, path)) is {} inEditor)
         {
            await worktrees.YieldToOrdinaryRider(inEditor.WorkTree, call.Cancel).caf();
            if(call.Tool == PrimaryToolCatalog.Close) throw new InvalidOperationException("This solution belongs to an ordinary Rider.");
            return Rpc.ToolResult(call.Id, $"Already open in ordinary Rider: {path}");
         }
         if(managementTarget == null && call.Tool == PrimaryToolCatalog.Close)
            return await ClosedByTheDeadline(call, path, worktrees.CloseUnregistered(path, CancellationToken.None)).caf();
         var target = managementTarget ?? throw new InvalidOperationException("Expected a configured main checkout or one of its linked worktrees.");
         if(desktop.Any(it => RegisteredWorktree.SamePath(it.WorkTree, target.Root)))
         {
            await worktrees.YieldToOrdinaryRider(target.Root, call.Cancel).caf();
            throw new InvalidOperationException($"An ordinary Rider owns this worktree: {target.Root}");
         }
         if(call.Tool == PrimaryToolCatalog.Close)
            return await ClosedByTheDeadline(call, path, worktrees.CloseRequested(target, path, false, CancellationToken.None)).caf();
         var solution = await target.SolutionFor([], path, call.Cancel).caf();
         using var lease = await worktrees.Use(target, solution, call.Deadline, call.Cancel).caf();
         return Rpc.ToolResult(call.Id, $"Ready: {path}");
      }
      var paths = FileArguments.Of(call.Arguments);
      var selector = (string?)call.Arguments["solutionName"];
      var (chosen, refusal) = routing.Choose(selector, paths);
      if(chosen is { DesktopRiders: { } desktopRiders })
      {
         await worktrees.YieldToOrdinaryRider(chosen.WorkTree, call.Cancel).caf();
         var edit = EditCall.Of(await catalog.Definition(call.Tool, call.Cancel).caf(), call.Arguments);
         return await WithLateEditOutcomes(call, chosen.WorkTree, () => AnsweredByTheDeadline(call, ForwardToTheDesktopRiders(call, desktopRiders, chosen.FilePath, edit), edit, chosen.WorkTree, inThePrivateRider: null)).caf();
      }
      if(!await catalog.Provides(call.Tool, call.Cancel).caf())
         return Rpc.ToolResult(call.Id, $"No tools build Royder serves provides '{call.Tool}'.", true);
      var explicitPath = AbsoluteSolution(selector);
      if(chosen == null && selector != null && explicitPath == null) return Rpc.ToolResult(call.Id, $"{refusal} {PrimaryToolCatalog.OpenOnDemand}", true);
      var absolutePaths = paths.Where(Path.IsPathFullyQualified).Select(Path.GetFullPath).ToArray();
      var anchor = chosen?.FilePath ?? explicitPath ?? absolutePaths.FirstOrDefault();
      var registration = anchor == null ? null : worktrees.Registration(anchor);
      if(registration == null) return Rpc.ToolResult(call.Id, anchor == null ? $"{refusal} {PrimaryToolCatalog.OpenOnDemand}" :
         chosen == null ? $"{refusal} {NotOpenable(anchor)}" : "The managed worktree is no longer registered.", true);
      return await WithLateEditOutcomes(call, registration.Root, () => InThePrivateRider(registration)).caf();

      async Task<JObject> InThePrivateRider(RegisteredWorktree worktree)
      {
         if(desktop.Any(it => RegisteredWorktree.SamePath(it.WorkTree, worktree.Root)))
         {
            await worktrees.YieldToOrdinaryRider(worktree.Root, call.Cancel).caf();
            throw new InvalidOperationException($"An ordinary Rider owns this worktree. Select its open solution: {worktree.Root}{(refusal == null ? "" : $". {refusal}")}");
         }
         if(selector == null && absolutePaths.Any(path => worktrees.Registration(path) != worktree))
            return Rpc.ToolResult(call.Id, "The files belong to different worktrees. Send one worktree per call.", true);
         var solutionPath = chosen?.FilePath ?? await worktrees.SolutionFor(worktree, absolutePaths, explicitPath, call.Cancel).caf();
         if(selector == null)
         {
            var candidate = new ServingSolution(Path.GetFileNameWithoutExtension(solutionPath), solutionPath, 0, desktopRiders: null);
            if(paths.Any(path => !candidate.Holds(new RequestedPath(candidate.Absolute(path)))))
               return Rpc.ToolResult(call.Id, "The named files do not all belong to the selected worktree.", true);
         }
         var edit = EditCall.Of(await catalog.Definition(call.Tool, call.Cancel).caf(), call.Arguments);
         var waitingSince = call.Deadline.Elapsed;
         var use = await worktrees.Use(worktree, solutionPath, call.Deadline, call.Cancel).caf();
         var inThePrivateRider = new SolutionInThePrivateRider(solutionPath, call.Deadline.Elapsed - waitingSince);
         return await AnsweredByTheDeadline(call, ForwardToThePrivateRider(call, worktree, inThePrivateRider, use, edit), edit, worktree.Root, inThePrivateRider).caf();
      }

      string NotOpenable(string path) =>
         Path.GetDirectoryName(path) is { } folder && !Directory.Exists(folder)
            ? $"Royder opens on demand only checkouts that exist, and {folder}, the folder of {path}, doesn't: was its worktree removed?"
            : $"Royder opens on demand only the checkouts of the repositories its settings trust, and {path} is in none of them: {settings.Trusted.Described}.";
   }

   /// <summary>
   ///   The answer of the worktree's own backend in the private Rider, at its own port: a close of another worktree,
   ///   which ends only that worktree's backend, can't cut it.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-07 every call went to the private Rider's base port, whose backend relayed it to the worktree's:
   ///   closing the relaying backend's worktree cut every call it relayed, an edit that landed among them.
   /// </remarks>
   async Task<JObject> ForwardToThePrivateRider(ReceivedToolCall call, RegisteredWorktree worktree, SolutionInThePrivateRider solution, ManagedWorktree.Lease use, EditCall? edit)
   {
      var sent = DateTime.UtcNow;
      // Held until the private Rider answers, also when the deadline answered the agent before then.
      using(use)
      {
         if(worktrees.Registration(solution.Path) != worktree) throw new InvalidOperationException("The worktree was replaced before dispatch.");
         call.Cancel.ThrowIfCancellationRequested();
         try
         {
            // Sent once: after dispatch the lease stays held even if the MCP client disconnects, and an edit is never replayed.
            var reply = await use.Backend.Send(call.RoutedTo(solution.Path, edit), CancellationToken.None).caf();
            if(edit != null && reply.SelectToken("result._meta") is JObject meta)
            {
               if((string?)meta[EditCall.UnfinishedKey] == EditCall.StillBeingApplied)
                  return await CancelledWithThePrivateRider("was still applying").caf();
               if(CancelledForUnansweredRescans(meta))
                  return await EndTheUnresponsiveRider().caf();
            }
            if((bool?)reply.SelectToken("result.isError") == true && !await use.StillServedByItsBackend().caf()) use.BackendNoLongerServes();
            return reply;
         }
         catch(HttpRequestException refused) when(refused.GetBaseException() is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
         {
            use.BackendNoLongerServes();
            return Rpc.ToolResult(call.Id, $"Rider's backend for {worktree.Root} no longer listens on its port, {use.Backend.Port}, so Royder sent it nothing. "
                                         + "Send the call again: Royder opens the worktree again in its private Rider.", true);
         }
         catch(HttpRequestException lost)
         {
            return await NoResultFromTheBackend(lost).caf();
         }
         catch(OperationCanceledException ex) when(ex.CancellationToken != call.Cancel)
         {
            if(edit != null) return await CancelledWithThePrivateRider("hadn't answered").caf();
            use.LostTheAnswerToTheCall(call.Tool, backendStillServes: false);
            throw;
         }
      }

      static bool CancelledForUnansweredRescans(JObject meta) =>
         (string?)meta[EditCall.UnfinishedKey] == EditCall.CancelledBeforeItBegan && meta[EditCall.FrontendNotAnsweringKey] is JValue { Value: true };

      async Task<JObject> EndTheUnresponsiveRider()
      {
         solution.EndingForAnUnresponsiveFrontend();
         await worktrees.EndThePrivateRiderAtOnce($"The frontend answered no rescan while {call.Tool} waited to begin in {worktree.Root}").caf();
         return Rpc.ToolResult(call.Id, "Cancelled before the edit began, so nothing was changed. Royder ended its private Rider because its frontend had stopped answering. "
                                      + "The next call opens the worktree again, cold.", true);
      }

      // The call may still be running in the backend, and an edit may still land.
      async Task<JObject> NoResultFromTheBackend(HttpRequestException lost)
      {
         var stillServes = await use.StillServedByItsBackend().caf();
         var until = use.LostTheAnswerToTheCall(call.Tool, stillServes);
         var what = lost.StatusCode is { } status
                       ? $"Rider's backend for {worktree.Root} answered this call with HTTP {(int)status}, not with its result. "
                       : $"Royder lost its connection to Rider's backend for {worktree.Root} while it ran this call: {lost.GetBaseException().Message}. ";
         var where = edit == null ? null : WhereItMayLand(edit, worktree.Root);
         var then = stillServes
                       ? where == null
                            ? "The backend still serves the worktree: send the call again."
                            : $"The backend still serves the worktree, and may still be applying the edit: it may have landed, or may still land, {where}. "
                            + "Check them before sending it again."
                       : $"The backend no longer answers, and the call may still be running there: Royder opens the worktree again from {until.ToLocalTime():HH:mm:ss}, "
                       + "when it can't be any more. "
                       + (where == null ? "Send the call again then." : $"The edit may have landed, or may still land until then, {where}: check them before sending it again.");
         return Rpc.ToolResult(call.Id, what + then, true);
      }

      // While the lease is held: until the Rider has ended, the edit may land.
      async Task<JObject> CancelledWithThePrivateRider(string rider)
      {
         var after = DateTime.UtcNow - sent;
         await worktrees.EndThePrivateRiderAtOnce($"Rider {rider} {call.Tool} in {worktree.Root} {after.TotalSeconds:0} seconds after it was sent").caf();
         var written = await worktree.FilesWrittenSince(sent, CancellationToken.None).caf();
         log.LogWarning("Cancelled {Tool} in {Worktree} with the private Rider; files written since it was sent: {Written}", call.Tool, worktree.Root, written.Count);
         return Rpc.ToolResult(call.Id, $"Cancelled: Rider {rider} this edit {after.TotalSeconds:0} seconds after Royder sent it, so Royder ended its private Rider, "
                                      + "and the edit with it: none of it can land later. "
                                      + (written.Count == 0
                                            ? "No file in the worktree was written since the edit was sent: none of it landed. "
                                            : $"Files in the worktree written since the edit was sent, by it or otherwise: {string.Join(", ", written.Take(10))}"
                                            + $"{(written.Count > 10 ? $" and {written.Count - 10} more" : "")}. Check them before going on. ")
                                      + "Every worktree that Rider had open opens again, cold, at its next call: retry the edit then.", true);
      }
   }

   /// <summary>
   ///   The answer <paramref name="answering"/> gives, an error's included, with the outcomes not yet told of edits in
   ///   the worktree at <paramref name="workTree"/> (<see cref="LateEditOutcomes"/>): unless <paramref name="call"/> asks
   ///   for the JSON form, which a program reads, such as the symbol linker, whose contract has no such block.
   /// </summary>
   async Task<JObject> WithLateEditOutcomes(ReceivedToolCall call, string workTree, Func<Task<JObject>> answering)
   {
      JObject answer;
      try { answer = await answering().caf(); }
      catch(Exception ex) when(!call.Cancel.IsCancellationRequested) { answer = Rpc.ToolResult(call.Id, ex.GetBaseException().Message, true); }
      return ((string?)call.Arguments["format"]).EqualsOrdinalIgnoreCase("json") ? answer : outcomes.AddedTo(answer, workTree);
   }

   /// <summary>
   ///   Rider's answer, or by the deadline, what Rider is still doing. An <paramref name="edit"/> it hasn't answered by
   ///   then it has begun, since the tools cancel one that hasn't begun by the deadline they are given
   ///   (<see cref="CallersDeadline"/>): it may still land. How it ended is told in the next answer for its worktree.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-03 an edit unanswered by the deadline was told to land still, whether Rider had begun it or not,
   ///   and in the private Rider nothing stopped one that hung: on 2026-12-02 a rename hung four minutes on Rider's main
   ///   thread, waiting for Rider's frontend, and could have landed over what the agent did after.
   /// </remarks>
   async Task<JObject> AnsweredByTheDeadline(ReceivedToolCall call, Task<JObject> forwarded, EditCall? edit, string workTree, SolutionInThePrivateRider? inThePrivateRider)
   {
      try { return await call.Deadline.Awaited(forwarded, call.Cancel).caf(); }
      catch(TimeoutException) when(!forwarded.IsCompleted)
      {
         if(edit == null)
            return Rpc.ToolResult(call.Id, $"Rider has not answered within {call.Deadline.Within.TotalSeconds:0} seconds, and MCP clients give up soon after. "
                                         + (inThePrivateRider?.RetryALateReadNow(call.Deadline) ?? "The call goes on in Rider: retry it in a minute."), true);

         var answered = DateTime.Now;
         if(inThePrivateRider is { EndingForUnansweredRescans: true })
         {
            _ = forwarded.ContinueWith(ended => outcomes.Record(workTree, RecoveryOutcome(ended, answered)), CancellationToken.None,
                                       TaskContinuationOptions.None, TaskScheduler.Default);
            return Rpc.ToolResult(call.Id, "Cancelled before the edit began, so nothing was changed. Royder is ending its private Rider because its frontend stopped answering. "
                                         + "Once it has ended, the next call opens the worktree again, cold.", true);
         }

         var where = WhereItMayLand(edit, workTree);
         _ = forwarded.ContinueWith(ended => outcomes.Record(workTree, LateOutcome(ended, answered, where)), CancellationToken.None,
                                    TaskContinuationOptions.None, TaskScheduler.Default);
         var applying = $"Rider began this edit and is still applying it {call.Deadline.Elapsed.TotalSeconds:0} seconds after Royder took up the call. It may still land, {where}";
         return Rpc.ToolResult(call.Id, inThePrivateRider != null
                                           ? $"{applying}, until about {answered + HowLongTheToolsGiveACall - call.Deadline.Elapsed + HowLongEndingThePrivateRiderTakes:HH:mm:ss}: "
                                           + "if Rider is still applying it then, Royder ends its private Rider, and the edit with it, so that none of it can land later. "
                                           + "Change none of those files until then. Royder's next answer for this worktree after then says how it ended."
                                           : $"{applying}, at any time: Royder never ends an ordinary Rider. Change none of those files until it has landed. "
                                           + "Royder's next answer for this worktree after Rider has answered says how it ended.", true);
      }

      string RecoveryOutcome(Task<JObject> ended, DateTime answered)
      {
         var what = $"What became of the {call.Tool} call that Royder answered at {answered:HH:mm:ss} while ending its private Rider";
         return ended.IsCompletedSuccessfully
                   ? $"{what}: {Rpc.TextOf(ended.Result)}"
                   : $"{what}: the edit was cancelled before it began. Ending the private Rider failed with {ended.Exception?.GetBaseException().Message ?? "cancellation"}.";
      }

      string LateOutcome(Task<JObject> ended, DateTime answered, string where)
      {
         var what = $"What became of the {call.Tool} call that Royder answered at {answered:HH:mm:ss}, while Rider was still applying its edit";
         if(ended.Status != TaskStatus.RanToCompletion)
            return $"{what}: Rider didn't answer it ({ended.Exception?.GetBaseException().Message ?? "cancelled"}), and its edit may still land, {where}.";
         var text = (string?)ended.Result.SelectToken("result.content[0].text") ?? (string?)ended.Result.SelectToken("error.message") ?? ended.Result.ToString();
         return $"{what}: {(text.Length > LateOutcomeLength ? text[..LateOutcomeLength] + " …" : text)}";
      }
   }

   /// <summary>
   ///   The desktop Riders' answer, sent to the port they share: again each second while the port refuses connections,
   ///   as it does while a desktop Rider's backend takes it over from one that closed its solution.
   /// </summary>
   static async Task<JObject> ForwardToTheDesktopRiders(ReceivedToolCall call, RiderEndpoint desktopRiders, string solution, EditCall? edit)
   {
      call.Cancel.ThrowIfCancellationRequested();
      return await desktopRiders.SendOnceThePortListens(() => call.RoutedTo(solution, edit), call.Cancel).caf();
   }

   /// <summary>Where <paramref name="edit"/> may land, its files named relative to <paramref name="workTree"/>.</summary>
   static string WhereItMayLand(EditCall edit, string workTree) =>
      edit.WhereItMayLand(path => Path.GetRelativePath(workTree, Path.GetFullPath(path, workTree)));

   /// <summary>
   ///   The answer to <c>close_worktree</c> for <paramref name="path"/>: closed, once Rider's backend for it and the
   ///   processes that backend started have exited, or nothing to close, or, by <paramref name="call"/>'s deadline, still
   ///   closing.
   /// </summary>
   /// <remarks>
   ///   <paramref name="closing"/> was started without the request's cancellation: once asked for, a close goes on whether
   ///   the client waits or not, since Rider may already be saving the project. Until 2026-11-25 the call waited for the
   ///   close however long it took, and agents were told only "The operation timed out." by their MCP client after 60
   ///   seconds, of closes that had in fact freed the folder: they could not tell whether to remove it.
   /// </remarks>
   /// <remarks>
   ///   Cloyt's <c>worktree remove</c> calls it before removing a worktree, and tells the answers apart by how
   ///   they begin: <c>Closed:</c>, <c>Still closing</c> and <c>Nothing to close</c> (2026-11-26). Keep those beginnings
   ///   until the answer carries its state as structured content, which the backlog has.
   /// </remarks>
   async Task<JObject> ClosedByTheDeadline(ReceivedToolCall call, string path, Task<bool> closing)
   {
      try
      {
         return Rpc.ToolResult(call.Id, await call.Deadline.Awaited(closing, call.Cancel).caf()
                                           ? $"Closed: {path}. Its Rider backend and the processes that backend started have exited."
                                           : $"Nothing to close: Royder has no project open for {path}");
      }
      catch(TimeoutException) when(!closing.IsCompleted)
      {
         _ = closing.ContinueWith(it => log.LogWarning("Closing {Path}, which close_worktree had answered was still closing, failed: {Reason}",
                                                       path, it.Exception!.GetBaseException().Message),
                                  CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
         return Rpc.ToolResult(call.Id, $"Still closing {path} after {call.Deadline.Within.TotalSeconds:0} seconds, and MCP clients give up soon after. "
                                        + "The close goes on: call close_worktree again, which answers Closed once Rider's backend for it "
                                        + "and the processes that backend started have exited.");
      }
   }

   /// <summary>The answer to <c>GET /health</c>, from what each Rider says of its own health now.</summary>
   public async Task<PrimaryHealth> Health(CancellationToken cancel)
   {
      var desktopRiders = await ordinary.Health(cancel).caf();
      var opening = worktrees.Opening;
      return new PrimaryHealth(desktopRiders, await worktrees.Health(cancel).caf(), opening);
   }

   public async Task Remove(string path, CancellationToken cancel)
   {
      if(!Path.IsPathFullyQualified(path)) throw new ArgumentException("An absolute worktree path is required.");
      path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
      var registered = worktrees.Registration(path);
      if(registered == null || !RegisteredWorktree.SamePath(registered.Root, path))
         throw new InvalidOperationException("Specify the root of a registered, trusted linked Git worktree.");
      var desktop = await ordinary.Solutions(cancel).caf();
      if(desktop.Any(it => RegisteredWorktree.SamePath(it.WorkTree, path)))
         throw new InvalidOperationException("An ordinary Rider has this worktree open.");
      await worktrees.CloseRequested(registered, path, true, cancel).caf();
   }

   static string? AbsoluteSolution(string? value) =>
      //refactor: SharedRiderHost.IsSolutionFilename checks the same two endings. One check, where both can reach it.
      value != null && Path.IsPathFullyQualified(value) && (value.EndsWithOrdinalIgnoreCase(".sln") || value.EndsWithOrdinalIgnoreCase(".slnx")) ? Path.GetFullPath(value) : null;
}
