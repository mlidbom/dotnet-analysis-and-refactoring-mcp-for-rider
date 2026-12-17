using System;
using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Protocol;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.Util;
using JetBrains.Util.Logging;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Serving;

/// <summary>A solution open in this Rider, whose calls this tools build answers.</summary>
sealed class LocalSolution(IMcpServer server, IMcpSolution solution) : OpenSolution(solution.Name, solution.FilePath)
{
   static readonly ILogger Log = Logger.GetLogger<LocalSolution>();

   readonly IMcpServer _server = server;
   readonly IMcpSolution _solution = solution;

   public override IReadOnlyList<ToolDefinition> Tools =>
      McpTools.Of(_solution.Solution)
              .Select(tool => new ToolDefinition
                              {
                                 Name = tool.Name,
                                 Description = tool.Description,
                                 Annotations = tool.Annotations,
                                 InputSchema = JsonOf.Value(tool.InputSchema),
                                 Meta = ToolDefinition.MetaOf(tool)
                              })
              .ToList();

   public override JsonRpcResponse Call(JsonRpcRequest request, string tool, JObject arguments)
   {
      var called = McpTools.Of(_solution.Solution).FirstOrDefault(it => it.Name == tool);
      if(called == null)
         return request.ToolError($"Unknown tool: {tool}");

      try
      {
         return request.ToolAnswer(new ToolCall(_solution, called, CallersDeadline.Of(request.Params), FaultsForSpecifications.Of(request.Params)).Answer(arguments));
      }
      catch(UnfinishedEdit unfinished)
      {
         return request.ToolError(unfinished.Message, unfinished.Meta);
      }
#pragma warning disable CA1031 //review: the boundary of a tool call, which answers its failure as the tool's error, as MCP has a tool report one, and logs it. The host's catch above it would answer a JSON-RPC error instead.
      catch(Exception exception)
      {
         // Warn, not Error: errors surface as IDE exception balloons, and a failing tool call is the caller's news.
         // As text: an exception kept keeps loaded every tools build its stack trace runs through.
         Log.Warn($"DotNetAnalysisAndRefactoringMcp tool '{tool}' failed: {exception}");
         return request.ToolError(ToolFailure.Line(exception, tool));
      }
#pragma warning restore CA1031
   }

   public override JObject Health()
   {
      var health = NameAndPath();
      try
      {
         health["indexing"] = new Indexing(_solution.Solution).IsRunning;
         health["pendingDiskChanges"] = _solution.Changes.Count + _solution.DiskSyncState.Locked(it => it.Stale.Count + it.AwaitingFirstCheck.Count);
         health["cachesCorrupted"] = CorruptedCaches.In(_solution.Solution);
         health["tools"] = _server.ToolsBuilds;
      }
#pragma warning disable CA1031 //review: the guard around one solution's health in /health, whose other solutions' health must go on: the failure is in the answer, as healthFailed, and in the log.
      catch(Exception exception)
      {
         // The solution's state is unknown, which must not read as ready: OpenSolutions.Health reads it as indexing.
         health["healthFailed"] = ToolFailure.Logged(exception, $"the health of '{Name}'");
      }
#pragma warning restore CA1031

      try
      {
         health["sourceGeneratorsReady"] = SourceGeneratorReadiness.Of(_solution.Solution);
      }
#pragma warning disable CA1031 //review: the guard around the source generators' part of a solution's health, whose other parts must go on: the failure is in the answer, as sourceGeneratorHealthFailed, which the README documents, and in the log.
      catch(Exception exception)
      {
         health["sourceGeneratorsReady"] = false;
         health["sourceGeneratorHealthFailed"] = ToolFailure.Logged(exception, $"source-generator readiness of '{Name}'");
      }
#pragma warning restore CA1031

      return health;
   }
}
