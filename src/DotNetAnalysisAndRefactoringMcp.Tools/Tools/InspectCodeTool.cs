#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JetBrains.Application.Progress;
using JetBrains.Application.Threading.Tasks;
using JetBrains.DocumentModel;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Daemon.SolutionAnalysis;
using JetBrains.ReSharper.Feature.Services.Daemon;
using JetBrains.ReSharper.Psi;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   inspect_code: ReSharper's inspections over files, folders, projects or the solution, run by the engine of Rider's
///   Inspect Code (<see cref="CollectInspectionResults"/>), in parallel and against Rider's live model: what
///   <c>jb inspectcode</c> does headless, without loading the solution again.
/// </summary>
/// <remarks>
///   <para>
///     The engine runs the files on worker threads, under read locks of its own, after committing documents, and
///     terminates the lifetime it is given when it's done. It's started on the main thread, as Rider's action starts it.
///   </para>
///   <para>
///     With current results for every requested file, <see cref="CollectInspectionResults.RunGlobalInspections"/> takes
///     saved issues and runs global usage inspections such as <c>UnusedMember.Global</c>.
///     <see cref="SolutionInspection"/> requests fresh results after a reload. Without them, or when
///     <see cref="CorruptedCaches"/> reports corruption, <see cref="CollectInspectionResults.RunLocalInspections"/>
///     runs the file daemon on every requested file.
///   </para>
///   <para>
///     Measured on Deskmancer, 1,749 files, in the sandbox (2026-11-15): 5.5 s with solution-wide analysis complete,
///     1,111 issues at warning; the main thread's watchdog reported nothing. Right after the solution opened, with that
///     analysis still running, the file daemon got through 1,140 files in the 100 s.
///   </para>
/// </remarks>
public sealed class InspectCodeTool : IMcpAsyncTool, IMcpExpandableTool
{
   /// <summary>Within the host's 120 seconds per call, for a caller that waits longer than that.</summary>
   static readonly TimeSpan LongestInspection = TimeSpan.FromSeconds(100);

   /// <summary>The time before the caller's deadline left for ending the inspection and writing the answer.</summary>
   static readonly TimeSpan ForTheAnswer = TimeSpan.FromSeconds(5);

   const int DefaultMaxResults = 200;

   readonly ISolution _solution;

   public InspectCodeTool(ISolution solution) => _solution = solution;

   public string Name => "inspect_code";
   public ToolAnnotations Annotations => ToolAnnotations.ReadOnly;

   public string Description =>
      "Run ReSharper's inspections over files, folders, projects or the whole solution, as Rider's Inspect Code does, " +
      "in parallel and against Rider's live model: the whole-solution sweep without jb inspectcode. Pass files, folders " +
      "or project files in 'filePaths' (or one in 'filePath'); none inspects the solution. Pass 'changedSince' (a git " +
      "ref) or 'changed: true' to inspect every source file changed since then, committed or not, and untracked ones. " +
      "Filter with minSeverity " +
      "('error'|'warning'|'suggestion'|'hint', default 'warning') and inspectionIds. Prints the count per inspection, " +
      "then rg-style 'line:column severity id: message' lines per file, up to maxResults. Stops 5 s before the caller's " +
      "deadline, about 50 s after the call, and answers what it inspected by then. After a reload it requests fresh " +
      "solution-wide analysis of the files. If unavailable, it inspects locally and omits global inspections such as " +
      "UnusedMember.Global. The answer says which ran. Issues are as Inspect Code reports them: some " +
      "inspections report once per declaration where get_diagnostics reports each occurrence.";

   public object InputSchema => new
                                {
                                   type = "object",
                                   properties = new
                                                {
                                                   filePath = new { type = "string", description = "A file, folder or project file to inspect." },
                                                   filePaths = new { type = "array", items = new { type = "string" }, description = "Files, folders or project files to inspect. None: the whole solution." },
                                                   changedSince = new { type = "string", description = "Inspect every source file changed since this git ref (committed or not) plus untracked ones, e.g. 'HEAD', 'origin/main'." },
                                                   changed = new { type = "boolean", description = "Shorthand for changedSince: 'HEAD': every modified or untracked source file." },
                                                   minSeverity = new { type = "string", description = "'error', 'warning' (default), 'suggestion' or 'hint'." },
                                                   inspectionIds = new { type = "array", items = new { type = "string" }, description = "Only these inspections, such as 'UnusedVariable'." },
                                                   maxResults = new { type = "integer", description = $"Issue lines to print; the rest are counted. Default {DefaultMaxResults}." }
                                                }
                                };

   object IMcpTool.Execute(JObject arguments) => throw new InvalidOperationException("Use the asynchronous tool dispatcher.");

   public JObject Expand(JObject arguments) => ChangedSinceArgument.Expand(arguments, _solution);

   internal static string CannotInspect(JObject arguments, string reason)
   {
      var paths = FileArguments.Of(arguments);
      var scope = paths.Count == 0 ? "the whole solution" : string.Join(", ", paths);
      return $"WARNING: {reason} Results may be stale for {scope}. Retry the inspection or check individual files with get_diagnostics.";
   }

   public async Task<object> ExecuteAsync(JObject arguments, McpToolExecution execution)
   {
      var paths = (arguments["filePaths"] as JArray)?.Select(it => it.ToString()).ToList() ?? [];
      if(arguments["filePath"]?.ToString() is { Length: > 0 } single) paths.Add(single);
      var minSeverity = Severities.Parse(arguments["minSeverity"]?.ToString()) ?? Severity.WARNING;
      var inspectionIds = (arguments["inspectionIds"] as JArray)?.Select(it => it.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
      var maxResults = arguments["maxResults"]?.Value<int>() ?? DefaultMaxResults;

      // No changed files is no files, not the whole solution, which no paths would otherwise mean.
      var changedScope = ChangedSinceArgument.ScopeOf(arguments);
      if(changedScope != null && ChangedSinceArgument.ErrorOf(arguments) is { } changedError)
         return new { error = $"Cannot list files {changedScope}: {changedError}" };
      if(changedScope != null && paths.Count == 0)
         return $"{changedScope}: no changed source files";
      var scopeLabel = changedScope == null ? "" : changedScope + ": ";

      var analysis = new SolutionInspection(_solution);
      var scope = await execution.Read(() => FilesIn(paths)).ConfigureAwait(false);
      if(scope.Files.Count == 0)
         return new { error = scopeLabel + (scope.NotFound.Count > 0 ? "Nothing to inspect in " + Listed(scope.NotFound) : "The solution has no files to inspect.") };

      var budget = HowLongInspectingMayTake(execution);
      if(budget == TimeSpan.Zero)
         return scopeLabel + "The deadline left no time to inspect." + scope.UncheckedFiles(_solution);

      var stopwatch = Stopwatch.StartNew();
      await analysis.Refresh(scope.Files, execution, budget).ConfigureAwait(false);
      var issues = new ConcurrentBag<InspectionIssue>();

      using var call = Lifetime.Define(Lifetime.Eternal, "DotNetAnalysisAndRefactoringMcp.inspect_code");
      var inspection = call.Lifetime.CreateNested();
      var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      inspection.Lifetime.OnTermination(() => done.TrySetResult(true));

      void Keep(IPsiSourceFile? file, IssuePointer issue)
      {
         if(file != null && InspectionIssue.Of(file, issue) is {} kept && Severities.AtLeast(kept.Severity, minSeverity)
         && (inspectionIds == null || inspectionIds.Contains(kept.InspectionId)))
            issues.Add(kept);
      }

      string? whyLocal = null;

      await _solution.Locks.Tasks.StartNew(call.Lifetime,
                                           Scheduling.MainGuard,
                                           () =>
                                           {
                                              var engine = new CollectInspectionResults(_solution, inspection, new ProgressIndicator(inspection.Lifetime));
                                              var files = new Stack<IPsiSourceFile>(scope.Files);
                                              whyLocal = analysis.WhyLocal(scope.Files);
                                              if(whyLocal == null)
                                                 engine.RunGlobalInspections(SimpleTaskExecutor.Instance,
                                                                             files,
                                                                             found =>
                                                                             {
                                                                                foreach(var issue in found) Keep(issue.File.File, issue);
                                                                             });
                                              else
                                                 engine.RunLocalInspections(files,
                                                                            (file, found) =>
                                                                            {
                                                                               foreach(var issue in found) Keep(file, issue);
                                                                               scope.Inspected(file);
                                                                            });
                                           })
                     .ConfigureAwait(false);

      var finished = await Task.WhenAny(done.Task, Task.Delay(HowLongInspectingMayTake(execution), call.Lifetime)).ConfigureAwait(false) == done.Task;
      if(!finished) inspection.Terminate();

      if(analysis.Reloaded)
         return scopeLabel + "Rider reloaded projects during inspection. Retry the inspection." + scope.UncheckedFiles(_solution, all: true);

      if(!finished && issues.IsEmpty && scope.InspectedCount == 0)
         return scopeLabel + "The inspection stopped before any files could be confirmed." + scope.UncheckedFiles(_solution);

      var answer = Answer(issues.ToList(), scope, whyLocal == null ? null : scope.InspectedCount, finished,
                          minSeverity, maxResults, stopwatch.Elapsed, whyLocal);
      return scopeLabel + answer + (finished ? "" : scope.UncheckedFiles(_solution));
   }

   /// <summary>
   ///   How long the inspection may go on from now: until <see cref="ForTheAnswer"/> before the caller's deadline, so
   ///   that the caller gets what was inspected by then, and at most <see cref="LongestInspection"/>.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-11 it was 100 s whatever the deadline: an inspection of 270 changed files went on past the
   ///   standalone primary's 55 s, which answered that Rider hadn't answered, and its caller got none of the issues.
   /// </remarks>
   internal static TimeSpan HowLongInspectingMayTake(McpToolExecution execution)
   {
      var beforeTheDeadline = execution.LeftOfTheCallersDeadline - ForTheAnswer;
      return beforeTheDeadline < TimeSpan.Zero ? TimeSpan.Zero
             : beforeTheDeadline < LongestInspection ? beforeTheDeadline
             : LongestInspection;
   }

   /// <summary>
   ///   The answer to an inspection of <paramref name="scope"/>:the <paramref name="issues"/> it found at
   ///   <paramref name="minSeverity"/> or above, counted by inspection, and the first <paramref name="maxResults"/> of
   ///   them by file. Its first lines say how long it <paramref name="took"/>; whether it <paramref name="finished"/>, or
   ///   stopped having inspected <paramref name="inspected"/> files, a count it has only when it inspected them one by
   ///   one; and why the inspections that need solution-wide analysis weren't run, <paramref name="solutionWideAnalysis"/>,
   ///   null when they were.
   /// </summary>
   string Answer(List<InspectionIssue> issues,
                 Scope scope,
                 int? inspected,
                 bool finished,
                 Severity minSeverity,
                 int maxResults,
                 TimeSpan took,
                 string? solutionWideAnalysis)
   {
      var root = SolutionRoot.Of(_solution);
      var answer = new StringBuilder();
      var files = issues.Select(it => it.File).Distinct().Count();
      answer.Append($"{issues.Count} issues at {Severities.Name(minSeverity)} or above in {files} files; ");
      answer.Append(finished
                           ? $"inspected {scope.Files.Count} files in {Seconds(took)}."
                           : inspected is {} count
                              ? $"stopped after {Seconds(took)}, having inspected {count} of {scope.Files.Count} files: narrow the scope for the rest."
                              : $"stopped after {Seconds(took)}, before every file was inspected: narrow the scope for the rest.").Append('\n');
      answer.Append(solutionWideAnalysis == null
                           ? "With solution-wide analysis: its inspections, such as UnusedMember.Global, are in."
                           : $"Solution-wide analysis {solutionWideAnalysis}, so its inspections, such as UnusedMember.Global, are left out.").Append('\n');
      if(scope.NotFound.Count > 0)
         answer.Append("Nothing to inspect in " + Listed(scope.NotFound)).Append('\n');
      if(issues.Count == 0) return answer.ToString().TrimEnd();

      answer.Append("by inspection:").Append('\n');
      foreach(var group in issues.GroupBy(it => (it.InspectionId, it.Severity)).OrderByDescending(it => it.Count()).ThenBy(it => it.Key.InspectionId, StringComparer.Ordinal))
         answer.Append($"  {group.Count(),5} {Severities.Name(group.Key.Severity)} {group.Key.InspectionId}").Append('\n');

      var printed = 0;
      foreach(var file in issues.GroupBy(it => it.File).OrderBy(it => it.Key, StringComparer.OrdinalIgnoreCase))
      {
         if(printed >= maxResults) break;
         answer.Append(root.Relative(file.Key)).Append('\n');
         InspectionIssue.AppendNotes(answer, file);
         foreach(var issue in file.OrderBy(it => it.Line).ThenBy(it => it.Column))
         {
            if(printed++ >= maxResults) break;
            answer.Append($"  {issue.Text}").Append('\n');
         }
      }

      if(issues.Count > maxResults)
         answer.Append($"({issues.Count - maxResults} more issues not printed: raise maxResults, or narrow with filePaths or inspectionIds)").Append('\n');
      return answer.ToString().TrimEnd();
   }

   /// <summary>The first few of <paramref name="paths"/>, and how many more: changed files in no project of the solution can be many.</summary>
   static string Listed(IReadOnlyList<string> paths) =>
      string.Join(", ", paths.Take(5)) + (paths.Count > 5 ? $", +{paths.Count - 5} more" : "");

   static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";

   sealed class Scope(List<IPsiSourceFile> files, List<string> notFound)
   {
      readonly ConcurrentDictionary<IPsiSourceFile, bool> _inspected = new();
      readonly Dictionary<IPsiSourceFile, string> _paths = files.ToDictionary(it => it, it => it.GetLocation().FullPath);
      public List<IPsiSourceFile> Files { get; } = files;
      public List<string> NotFound { get; } = notFound;
      public int InspectedCount => _inspected.Count;
      public void Inspected(IPsiSourceFile file) => _inspected.TryAdd(file, true);

      /// <summary>The global pass reports only findings. On timeout it cannot vouch for a clean file.</summary>
      public string UncheckedFiles(ISolution solution, bool all = false)
      {
         var root = SolutionRoot.Of(solution);
         var missing = _paths.Where(it => all || !_inspected.ContainsKey(it.Key)).Select(it => root.Relative(it.Value)).ToList();
         return missing.Count == 0 ? "" : "\nWARNING: Results may be stale or incomplete. Check these files with get_diagnostics:\n  "
                                         + string.Join("\n  ", missing);
      }
   }

   /// <summary>
   ///   The source files of the projects, under the folders, and the files the paths name; every project's when there
   ///   are no paths. A project file stands for its project's files.
   /// </summary>
   Scope FilesIn(IReadOnlyCollection<string> paths)
   {
      var all = _solution.GetAllProjects()
                         .Where(it => !it.ProjectFileLocation.IsEmpty)
                         .SelectMany(project => project.GetAllProjectFiles().Select(file => (Project: project, Source: file.ToSourceFile())))
                         .Where(it => it.Source != null && it.Source.IsValid())
                         .GroupBy(it => it.Source!.GetLocation().FullPath, StringComparer.OrdinalIgnoreCase)
                         .Select(it => it.First())
                         .ToList();
      if(paths.Count == 0) return new Scope([.. all.Select(it => it.Source!)], []);

      var root = SolutionRoot.Of(_solution);
      var files = new Dictionary<string, IPsiSourceFile>(StringComparer.OrdinalIgnoreCase);
      var notFound = new List<string>();
      foreach(var path in paths)
      {
         var full = Path.GetFullPath(root.Absolute(SolutionRoot.Trimmed(path)) ?? path);
         var matches = all.Where(it => string.Equals(it.Project.ProjectFileLocation.FullPath, full, StringComparison.OrdinalIgnoreCase)
                                    || IsInOrIs(it.Source!.GetLocation().FullPath, full))
                          .ToList();
         if(matches.Count == 0) notFound.Add(path);
         foreach(var match in matches) files[match.Source!.GetLocation().FullPath] = match.Source!;
      }

      return new Scope([.. files.Values], notFound);
   }

   static bool IsInOrIs(string path, string folderOrFile) =>
      string.Equals(path, folderOrFile, StringComparison.OrdinalIgnoreCase)
   || path.StartsWith(folderOrFile.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
