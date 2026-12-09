using System.Collections.Generic;
using DotNetAnalysisAndRefactoringMcp.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Protocol;

public class InitializeResult
{
   [JsonProperty("protocolVersion")]
   public string ProtocolVersion { get; set; } = "2025-03-26";

   [JsonProperty("capabilities")]
   public ServerCapabilities Capabilities { get; set; } = new ServerCapabilities();

   [JsonProperty("serverInfo")]
   public ServerInfo ServerInfo { get; set; } = new ServerInfo();

   [JsonProperty("instructions")]
   public string Instructions { get; set; }
}

public class ServerCapabilities
{
   [JsonProperty("tools")]
   public ToolsCapability Tools { get; set; } = new ToolsCapability();
}

public class ToolsCapability
{
   /// <summary>The server sends <c>notifications/tools/list_changed</c> when it swaps in a new tools build.</summary>
   [JsonProperty("listChanged")]
   public bool ListChanged { get; set; } = true;
}

public class ServerInfo
{
   [JsonProperty("name")]
   public string Name { get; set; } = "dotnet-analysis-and-refactoring-mcp";

   [JsonProperty("version")]
   public string Version { get; set; } = "0.13.0";
}

public class ToolsListResult(IReadOnlyList<ToolDefinition> tools)
{
   [JsonProperty("tools")]
   public IReadOnlyList<ToolDefinition> Tools { get; } = tools;
}

public class ToolDefinition
{
   [JsonProperty("name")]
   public string Name { get; set; }

   [JsonProperty("description")]
   public string Description { get; set; }

   [JsonProperty("inputSchema")]
   public object InputSchema { get; set; }

   [JsonProperty("annotations", NullValueHandling = NullValueHandling.Ignore)]
   public object Annotations { get; set; }

   /// <summary>
   ///   MCP's <c>_meta</c>: what particular clients read about the tool. Claude Code's <c>anthropic/alwaysLoad</c>, for
   ///   an <see cref="IMcpAlwaysLoadedTool"/>, and <see cref="EditCall.EditsFilesKey"/>, for an <see cref="IMcpEditTool"/>,
   ///   which the standalone primary reads.
   /// </summary>
   [JsonProperty("_meta", NullValueHandling = NullValueHandling.Ignore)]
   public object Meta { get; set; }

   /// <summary>The <c>_meta</c> of <paramref name="tool"/>: none, unless Claude Code is to load it up front, or it edits files.</summary>
   public static JObject MetaOf(IMcpTool tool)
   {
      var meta = new JObject();
      if(tool is IMcpAlwaysLoadedTool) meta["anthropic/alwaysLoad"] = true;
      if(tool is IMcpEditTool) meta[EditCall.EditsFilesKey] = true;
      return meta.Count == 0 ? null : meta;
   }
}

/// <summary>The result of a <c>tools/call</c>: a tool's answer, or why no tool could answer, as one block of text.</summary>
public class CallToolResult
{
   CallToolResult(string text, bool isError, JObject meta)
   {
      Content = [new ContentBlock { Text = text }];
      IsError = isError;
      Meta = meta;
   }

   [JsonProperty("content")]
   public IReadOnlyList<ContentBlock> Content { get; }

   [JsonProperty("isError")]
   public bool IsError { get; }

   /// <summary>MCP's <c>_meta</c> of the result, such as <see cref="EditCall.UnfinishedKey"/>, which the standalone primary reads.</summary>
   [JsonProperty("_meta", NullValueHandling = NullValueHandling.Ignore)]
   public JObject Meta { get; }

   /// <summary>A tool's answer, <paramref name="text"/>.</summary>
   public static CallToolResult Answer(string text) => new(text, isError: false, meta: null);

   /// <summary>That no tool could answer, saying why in <paramref name="message"/>, with the result's <paramref name="meta"/>, if any.</summary>
   public static CallToolResult Error(string message, JObject meta) => new(message, isError: true, meta);
}

public class ContentBlock
{
   [JsonProperty("type")]
   public string Type { get; set; } = "text";

   [JsonProperty("text")]
   public string Text { get; set; }
}
