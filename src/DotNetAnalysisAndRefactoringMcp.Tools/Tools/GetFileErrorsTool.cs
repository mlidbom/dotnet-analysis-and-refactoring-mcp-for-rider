using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using JetBrains.Application;
using JetBrains.ProjectModel;
using JetBrains.Util;
using Newtonsoft.Json.Linq;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.FileErrors;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

public class GetFileErrorsTool : IMcpTool, IMcpExpandableTool
{
   const int DefaultMaxDiagnostics = 50;

   readonly ISolution _solution;

   public GetFileErrorsTool(ISolution solution) => _solution = solution;

   public string Name => "get_file_errors";
   public ToolAnnotations Annotations => ToolAnnotations.ReadOnly;

   public string Description =>
      "Fast check for syntax errors and unresolved references in a file, from the PSI tree: not every compile error, " +
      "such as a type mismatch or two tuple elements of one name, which get_diagnostics, or inspect_code with changedSince, reports. " +
      "Each unresolved reference is reported once, at its outermost unresolved qualifier; one in a doc comment, such as a cref, " +
      "is a warning, as the compiler's CS1574 is. Errors come first, " +
      "capped by 'maxDiagnostics'. Pass 'filePaths' to check several files, or 'changedSince' (a git ref) / " +
      "'changed: true' to check every changed source file in one call (errors only).";

   public object InputSchema => new
                                {
                                   type = "object",
                                   properties = new
                                                {
                                                   filePath = new
                                                              {
                                                                 type = "string",
                                                                 description = "Path to the file to check, absolute or relative to the solution root"
                                                              },
                                                   filePaths = new
                                                               {
                                                                  type = "array",
                                                                  description = "Paths to check in batch. Results are concatenated with separators. Alternative to single 'filePath' parameter.",
                                                                  items = new { type = "string" }
                                                               },
                                                   changedSince = new
                                                                  {
                                                                     type = "string",
                                                                     description = "Check every source file changed since this git ref (committed or not) plus untracked ones, e.g. 'HEAD', 'origin/main'. Reports only files with errors."
                                                                  },
                                                   changed = new
                                                             {
                                                                type = "boolean",
                                                                description = "Shorthand for changedSince: 'HEAD' — every modified or untracked source file."
                                                             },
                                                   maxDiagnostics = new
                                                                    {
                                                                       type = "integer",
                                                                       description = $"Maximum diagnostics to list per call (errors first). The total is always printed. Default: {DefaultMaxDiagnostics}."
                                                                    }
                                                },
                                   required = Array.Empty<string>()
                                };

   public JObject Expand(JObject arguments) => ChangedSinceArgument.Expand(arguments, _solution);

   public object Execute(JObject arguments)
   {
      if(ChangedSinceArgument.ScopeOf(arguments) is { } changedScope)
         return ExecuteChanged(arguments, changedScope);

      return ToolBatch.Of(arguments, "filePaths", item: "filePath")?.Run(ExecuteSingle) ?? ExecuteSingle(arguments);
   }

   object ExecuteSingle(JObject arguments)
   {
      var filePath = arguments["filePath"]?.ToString();
      if(string.IsNullOrEmpty(filePath))
         return new { error = "filePath is required" };

      return Inspect(filePath).Render(Relative(filePath), MaxDiagnostics(arguments));
   }

   /// <summary>
   /// Errors only, in files that have any: the shape a post-edit or pre-commit hook wants.
   /// </summary>
   object ExecuteChanged(JObject arguments, string scope)
   {
      if(ChangedSinceArgument.ErrorOf(arguments) is { } error)
         return new { error = $"Cannot list files {scope}: {error}" };

      var changed = (arguments["filePaths"] as JArray)?.Select(x => x.ToString()).ToList() ?? new List<string>();
      if(changed.Count == 0)
         return $"{scope}: no changed source files";

      // Untracked scratch files and other projects' files are not this solution's to check.
      var files = changed.Where(IsInSolution).ToList();
      var outside = changed.Except(files).ToList();

      var reports = files.Select(file => (file, report: InspectIsolated(file))).ToList();
      var failing = reports.Where(x => x.report.Failed).ToList();
      var withErrors = failing.Count(x => x.report.Errors.Any());
      var errors = failing.Sum(x => x.report.Errors.Count());

      var text = new StringBuilder();
      text.Append($"{scope}: {files.Count} files checked, {withErrors} with errors, {errors} errors");
      if(failing.Count > withErrors)
         text.Append($", {failing.Count - withErrors} could not be wholly checked");

      if(outside.Count > 0)
      {
         var listed = string.Join(", ", outside.Take(3).Select(Relative));
         var more = outside.Count > 3 ? $", +{outside.Count - 3} more" : "";
         text.Append('\n').Append($"skipped {outside.Count} changed files in no project of this solution ({listed}{more})");
      }

      var budget = MaxDiagnostics(arguments);
      foreach(var (file, report) in failing)
      {
         text.Append('\n').Append('\n');
         text.Append(report.RenderErrors(Relative(file), ref budget));
      }

      return text.ToString();
   }

   FileReport InspectIsolated(string filePath)
   {
      try
      {
         return Inspect(filePath);
      }
      catch(Exception exception) when(exception is not OperationCanceledException)
      {
         // One file of the changed ones: its failure is its report in the answer, and the other files are still checked.
         Interruption.Current.CheckAndThrow();
         return FileReport.Failure(ToolFailure.Logged(exception, Relative(filePath)));
      }
   }

   FileReport Inspect(string filePath)
   {
      var resolved = PsiHelpers.ResolveFile(_solution, filePath);
      if(!resolved.IsFound)
         return FileReport.Failure(resolved.Error);

      return SourceErrors.Inspect(resolved.SourceFile);
   }

   bool IsInSolution(string path) =>
      _solution.FindProjectItemsByLocation(VirtualFileSystemPath.Parse(path, InteractionContext.SolutionContext))
               .OfType<IProjectFile>()
               .Any();

   string Relative(string path) =>
      SolutionRoot.Of(_solution).Relative(path);

   static int MaxDiagnostics(JObject arguments)
   {
      var max = arguments["maxDiagnostics"]?.Value<int>() ?? DefaultMaxDiagnostics;

      return max > 0 ? max : DefaultMaxDiagnostics;
   }
}
