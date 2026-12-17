#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   A call of a tool that edits source files, and isn't a dry run: a call whose edit may land in files on disk. Royder
///   never tells its caller that such a call failed, or went unanswered, while its edit can still land.
/// </summary>
/// <remarks>
///   <para>
///     On 2026-12-02 a rename hung four minutes on Rider's main thread, waiting for Rider's frontend to make a file
///     writable. The call's timeout ended the call, not the rename: the agent was told the call had timed out while the
///     rename could still land, over whatever the agent did next. See <c>ToolCall</c> and the standalone primary's
///     <c>PrimaryRequests</c> for what each now answers.
///   </para>
///   <para>
///     Shared with the standalone primary, which compiles it in: it answers for an edit Rider hasn't finished by its
///     deadline, and reads <see cref="UnfinishedKey"/> of the tools' answers.
///   </para>
/// </remarks>
public sealed class EditCall
{
   /// <summary>The key, in the <c>_meta</c> of a tool's definition, that marks a tool that edits source files.</summary>
   public const string EditsFilesKey = "dev.magnus.royder/editsFiles";

   /// <summary>
   ///   The key, in the <c>_meta</c> of an edit's answer, that says the call ended before its edit did:
   ///   <see cref="CancelledBeforeItBegan"/> or <see cref="StillBeingApplied"/>.
   /// </summary>
   public const string UnfinishedKey = "dev.magnus.royder/unfinishedEdit";

   /// <summary>
   ///   True beside <see cref="CancelledBeforeItBegan"/> only when the edit waited for Rider's frontend to answer
   ///   a rescan and it answered none. The primary can then end its private Rider.
   /// </summary>
   public const string FrontendNotAnsweringKey = "dev.magnus.royder/frontendNotAnswering";

   /// <summary>Rider hadn't begun the edit by the caller's deadline: it was cancelled, and never begins.</summary>
   public const string CancelledBeforeItBegan = "cancelledBeforeItBegan";

   /// <summary>Rider had begun the edit and was still applying it when the call timed out: it may still land.</summary>
   public const string StillBeingApplied = "stillBeingApplied";

   const int FilesListed = 5;

   readonly JObject _arguments;

   EditCall(JObject arguments) => _arguments = arguments;

   /// <summary>The call of a tool whose definition marks it as one that edits files (<see cref="EditsFilesKey"/>), unless it is a dry run.</summary>
   public static EditCall? Of(JObject? toolDefinition, JObject arguments) =>
      toolDefinition?["_meta"]?[EditsFilesKey]?.Type == JTokenType.Boolean && toolDefinition["_meta"]![EditsFilesKey]!.Value<bool>()
         ? OfAnEditTool(arguments)
         : null;

   /// <summary>The call of a tool that edits files, with <paramref name="arguments"/>, unless it is a dry run.</summary>
   public static EditCall? OfAnEditTool(JObject arguments) =>
      arguments["dryRun"] is { Type: JTokenType.Boolean } dryRun && dryRun.Value<bool>() ? null : new EditCall(arguments);

   /// <summary>
   ///   Where its edit may land, in words: in the files the call names, in the other files of a wider scope it asks for,
   ///   such as <c>apply_suggestions</c>' project, and in any other file the edit changes, such as those that use a symbol
   ///   it names. Its paths are given by <paramref name="relative"/>.
   /// </summary>
   /// <remarks>
   ///   Which other files an edit changes, Rider knows only once it has applied it: a rename changes every file that
   ///   uses the symbol. While it is still applying it, the files can't be asked for: Rider's main thread is in the edit.
   /// </remarks>
   public string WhereItMayLand(Func<string, string> relative)
   {
      var files = FileArguments.Of(_arguments);
      var named = files.Count == 0
                     ? ""
                     : string.Join(", ", files.Take(FilesListed).Select(relative)) + (files.Count > FilesListed ? $" and {files.Count - FilesListed} more files" : "");
      var scope = _arguments["scope"]?.ToString() is { Length: > 0 } wider && wider != "file" ? $"the other files of its {wider}" : "";
      var symbols = SymbolsNamed(relative).ToList();
      var others = (named.Length + scope.Length == 0 ? "any file it changes" : "any other file it changes")
                 + (symbols.Count == 0 ? "" : ", such as those that declare or use " + string.Join(", ", symbols));

      return "in " + string.Join(", and in ", new[] { named, scope, others }.Where(it => it.Length > 0));
   }

   /// <summary>The symbols the call names, by name or by position, such as those a batch of renames renames.</summary>
   IEnumerable<string> SymbolsNamed(Func<string, string> relative)
   {
      var items = _arguments["renames"] is JArray renames ? renames.OfType<JObject>().ToList() : [_arguments];
      var named = items.Select(item => item["symbolName"]?.ToString() is { Length: > 0 } name
                                          ? name
                                          : item["filePath"]?.ToString() is { Length: > 0 } file && item["line"] != null
                                             ? $"the symbol at {relative(file)}:{item["line"]}:{item["column"]}"
                                             : null)
                       .OfType<string>()
                       .Distinct()
                       .ToList();

      return named.Count <= FilesListed ? named : [.. named.Take(FilesListed), $"{named.Count - FilesListed} more symbols"];
   }
}
