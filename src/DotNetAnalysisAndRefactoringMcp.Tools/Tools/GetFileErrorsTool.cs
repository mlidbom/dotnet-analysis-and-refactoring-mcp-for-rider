using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using JetBrains.Application;
using JetBrains.Metadata.Reader.Impl;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Resolve;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;
using JetBrains.Util;
using Newtonsoft.Json.Linq;
using DotNetAnalysisAndRefactoringMcp.Disk;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

public class GetFileErrorsTool : IMcpTool, IMcpExpandableTool
{
   const int DefaultMaxDiagnostics = 50;

   // Members the compiler binds by pattern rather than by name at a call site. When one does not resolve, the
   // usual cause is a source generator whose output Rider has not seen, not a broken file.
   static readonly HashSet<string> PatternMembers = new HashSet<string>
                                                    {
                                                       "Deconstruct",
                                                       "GetEnumerator",
                                                       "GetAsyncEnumerator",
                                                       "MoveNext",
                                                       "Current",
                                                       "GetAwaiter",
                                                       "GetResult",
                                                       "Dispose",
                                                       "Add",
                                                       "Slice",
                                                    };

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

      var sourceFile = resolved.SourceFile;
      var psiFile = PsiHelpers.GetPsiFile(sourceFile);
      if(psiFile == null)
         return FileReport.Failure("Could not get PSI tree for file");

      // Analysis below may reach ReSharper code that reads the ambient compilation context.
      using var context = CompilationContexts.For(sourceFile);
      var unloaded = UnloadedProject(sourceFile);
      if(unloaded != null)
         return FileReport.Failure(unloaded);

      var report = new FileReport();
      foreach(var node in psiFile.Descendants())
      {
         try
         {
            Inspect(node, report);
         }
         catch(Exception exception) when(exception is not OperationCanceledException)
         {
            // ReSharper can throw from deep inside its own analysis (observed: injected-PSI
            // collection over a stale chameleon). One bad node must not lose the whole file.
            Interruption.Current.CheckAndThrow();
            report.InspectionFailed(exception);
         }
      }

      return report;
   }

   /// <summary>
   /// A project whose references are not loaded or restored resolves nothing, and listing every unresolved
   /// name in it buries the one useful fact (observed: 81k characters for one file).
   /// </summary>
   static string UnloadedProject(IPsiSourceFile sourceFile)
   {
      var module = sourceFile.PsiModule;
      var objectType = module.GetPredefinedType().Object.GetTypeElement();
      var listType = TypeElementUtil.GetTypeElementByClrName(new ClrTypeName("System.Collections.Generic.List`1"), module);
      if(objectType != null && listType != null)
         return null;

      var project = sourceFile.GetProject()?.Name ?? module.DisplayName;

      return $"Project {project} is not loaded or restored in Rider (System.Object or List<T> does not resolve), "
           + "so diagnostics are unavailable. Reload or restore the project in Rider, or use dotnet build.";
   }

   static void Inspect(ITreeNode node, FileReport report)
   {
      // Syntax errors.
      if(node is IErrorElement errorElement)
         report.Add(node, "error", errorElement.ErrorDescription);

      // A reference inside a string literal is an injected language (regex, HTML, ...), never a
      // compile error, and asking for it triggers ReSharper's injected-PSI scan of the whole file.
      if(PsiHelpers.IsLiteral(node))
         return;

      // Unresolved references. A '_' is a discard (`out _`, `(_, x)`), never a name to resolve.
      foreach(var reference in node.GetReferences())
      {
         if(reference.GetName() == "_")
            continue;

         var resolution = reference.Resolve();
         var errorType = resolution.ResolveErrorType;
         if(IsNoFailure(errorType))
            continue;

         var name = reference.GetName();
         if(IsInADocComment(node))
         {
            report.AddUnresolvedInADocComment(reference, name);
            continue;
         }

         if(errorType == ResolveErrorType.ACCESS_RIGHTS && MissingFriendGrant.For(resolution, node.GetPsiModule()) is {} note)
         {
            report.AddInaccessible(node, name, note);
            continue;
         }

         var severity = errorType == ResolveErrorType.DYNAMIC ? "warning" : "error";
         var unverified = MayBeGenerated(node, name) ? " (unverified: may be source-generated)" : "";
         report.AddUnresolved(node, severity, $"Cannot resolve symbol '{name}'{unverified}");
      }
   }

   static bool IsInADocComment(ITreeNode node) => node is IDocCommentBlock || node.GetContainingNode<IDocCommentBlock>() != null;

   /// <summary>
   ///   Whether a reference that didn't resolve to an element failed nonetheless: not when resolving it is pointless, nor
   ///   when it deconstructs a tuple, which has no <c>Deconstruct</c> method to resolve to, since the compiler
   ///   deconstructs it itself. Until 2026-11-15 each such deconstruction was reported as an unresolved 'Deconstruct'.
   /// </summary>
   static bool IsNoFailure(ResolveErrorType errorType) =>
      errorType == ResolveErrorType.OK
   || errorType == ResolveErrorType.IGNORABLE
   || errorType == CSharpResolveErrorType.VALUETUPLE_DECONSTRUCTION
   || errorType == CSharpResolveErrorType.ITUPLE_DECONSTRUCTION;

   /// <summary>
   /// Whether an unresolved name could be a member a source generator adds: a pattern member, or a member of
   /// a partial type (the qualifier's, or the enclosing one for an unqualified name).
   /// </summary>
   static bool MayBeGenerated(ITreeNode node, string name)
   {
      if(PatternMembers.Contains(name))
         return true;

      if(node is IReferenceExpression { QualifierExpression: {} qualifier })
         return IsPartial(qualifier.Type().GetTypeElement());

      return node is IReferenceExpression && IsPartial(node.GetContainingNode<IClassLikeDeclaration>()?.DeclaredElement);
   }

   static bool IsPartial(ITypeElement type) =>
      type != null && type.GetDeclarations().OfType<IClassLikeDeclaration>().Any(x => x.IsPartial);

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

   /// <summary>
   /// The diagnostics of one file, deduplicated as they arrive.
   /// </summary>
   sealed class FileReport
   {
      readonly List<DiagnosticEntry> _entries = new List<DiagnosticEntry>();
      readonly Dictionary<(int, int), DiagnosticEntry> _unresolvedAt = new Dictionary<(int, int), DiagnosticEntry>();

      /// <summary>By the line, and where on it the attribute's value begins: the first name in it not resolved.</summary>
      readonly Dictionary<(int, int), DiagnosticEntry> _unresolvedInAttributeValue = new Dictionary<(int, int), DiagnosticEntry>();
      readonly Dictionary<string, int> _inspectionFailures = new Dictionary<string, int>();
      readonly HashSet<string> _missingGrants = new();
      string _failure;

      /// <summary>Whether the file is worth showing in changed mode: it has errors, or wasn't wholly checked.</summary>
      public bool Failed => _failure != null || Errors.Any() || _inspectionFailures.Count > 0;

      public IEnumerable<DiagnosticEntry> Errors => _entries.Where(x => x.Severity == "error");

      public static FileReport Failure(string message) => new FileReport { _failure = message };

      public void Add(ITreeNode node, string severity, string message)
      {
         var entry = Entry(node, severity, message);
         if(entry != null && !_entries.Any(x => x.Line == entry.Line && x.Column == entry.Column && x.Message == entry.Message))
            _entries.Add(entry);
      }

      public void AddInaccessible(ITreeNode node, string name, string note)
      {
         _missingGrants.Add(note);
         AddUnresolved(node, "error", $"Cannot access symbol '{name}'");
      }

      /// <remarks>
      /// <c>journey.Departing</c> starts where <c>journey</c> does, and the walk visits the outer node first.
      /// The later, inner entry at the same position is the root cause, so it replaces the earlier one.
      /// </remarks>
      public void AddUnresolved(ITreeNode node, string severity, string message)
      {
         var entry = Entry(node, severity, message);
         if(entry == null)
            return;

         if(_unresolvedAt.TryGetValue((entry.Line, entry.Column), out var outer))
            _entries.Remove(outer);

         _unresolvedAt[(entry.Line, entry.Column)] = entry;
         _entries.Add(entry);
      }

      /// <summary>
      ///   A name in a doc comment that ReSharper doesn't resolve, such as a cref's, as a warning: the compiler's
      ///   <c>CS1574</c> is one, given only where the documentation file is generated, and ReSharper fails on some crefs
      ///   that the compiler resolves (<see cref="CrefsReSharperDoesntResolve"/>). Of an attribute's value, such as
      ///   <c>Archive.MovingIn.Done</c>, only the first name it doesn't resolve, at that name: the names after it can't
      ///   resolve once it doesn't.
      /// </summary>
      /// <remarks>
      ///   Until 2026-12-11 each was an error at the start of its doc comment, which listed only the last of them: a check
      ///   of the changed files listed crefs of Cloyt's that its build resolves, as errors.
      /// </remarks>
      public void AddUnresolvedInADocComment(IReference reference, string name)
      {
         var range = reference.GetDocumentRange();
         if(!range.IsValid())
            return;

         var (line, column) = PsiHelpers.GetLineColumn(range.StartOffset);
         var lineText = PsiHelpers.LineText(range.Document, line);
         var attributeValue = (line, lineText.LastIndexOf("=\"", Math.Min(column - 1, lineText.Length - 1), StringComparison.Ordinal));
         if(_unresolvedInAttributeValue.TryGetValue(attributeValue, out var first))
         {
            if(first.Column <= column)
               return;
            _entries.Remove(first);
         }

         var knownMistake = CrefsReSharperDoesntResolve.IsToAnExtensionBlocksMember(name) ? $" ({CrefsReSharperDoesntResolve.ToAnExtensionBlocksMember})" : "";
         var entry = new DiagnosticEntry
                     {
                        Severity = "warning",
                        Message = $"Cannot resolve symbol '{name}' in a doc comment{knownMistake}",
                        Line = line,
                        Column = column,
                        Text = lineText.Trim()
                     };
         _unresolvedInAttributeValue[attributeValue] = entry;
         _entries.Add(entry);
      }

      public void InspectionFailed(Exception exception)
      {
         var type = exception.GetType().Name;
         _inspectionFailures[type] = _inspectionFailures.TryGetValue(type, out var count) ? count + 1 : 1;
      }

      public string Render(string filePath, int max)
      {
         if(_failure != null)
            return $"{filePath} — error: {_failure}";

         var ordered = Ordered();
         var text = new StringBuilder();
         text.Append($"{filePath} — {ordered.Count} {(ordered.Count == 1 ? "diagnostic" : "diagnostics")}");
         if(ordered.Count > max)
            text.Append($" (showing {max}; raise maxDiagnostics to see more)");
         text.Append('\n');

         foreach(var note in _missingGrants) text.Append(note).Append('\n');
         foreach(var entry in ordered.Take(max))
            entry.AppendTo(text);

         AppendPartial(text);

         return text.ToString().TrimEnd();
      }

      public string RenderErrors(string filePath, ref int budget)
      {
         if(_failure != null)
            return $"=== {filePath} ===\nerror: {_failure}";

         var errors = Errors.OrderBy(x => x.Line).ThenBy(x => x.Column).ToList();
         var text = new StringBuilder($"=== {filePath} — {errors.Count} errors ===\n");
         var shown = Math.Max(0, Math.Min(budget, errors.Count));
         foreach(var note in _missingGrants) text.Append(note).Append('\n');
         foreach(var entry in errors.Take(shown))
            entry.AppendTo(text);

         if(shown < errors.Count)
            text.Append($"(+{errors.Count - shown} more; raise maxDiagnostics to see them)\n");

         budget -= shown;
         AppendPartial(text);

         return text.ToString().TrimEnd();
      }

      List<DiagnosticEntry> Ordered() =>
         _entries
           .OrderBy(x => x.Severity == "error" ? 0 : 1)
           .ThenBy(x => x.Line)
           .ThenBy(x => x.Column)
           .ToList();

      void AppendPartial(StringBuilder text)
      {
         if(_inspectionFailures.Count == 0)
            return;

         var count = _inspectionFailures.Values.Sum();
         var types = string.Join(", ", _inspectionFailures.Keys);
         text.Append($"\nReSharper could not inspect {count} nodes ({types}); results for this file are partial");
      }

      static DiagnosticEntry Entry(ITreeNode node, string severity, string message)
      {
         var range = TreeNodeExtensions.GetDocumentRange(node);
         if(!range.IsValid())
            return null;

         var (line, column) = PsiHelpers.GetLineColumn(range.StartOffset);

         return new DiagnosticEntry
                {
                   Severity = severity,
                   Message = message,
                   Line = line,
                   Column = column,
                   Text = PsiHelpers.TruncateSnippet(node.GetText(), 200)
                };
      }
   }

   class DiagnosticEntry
   {
      public string Severity;
      public string Message;
      public int Line;
      public int Column;
      public string Text;

      /// <summary>Its line, <c>  6:17 error: Cannot resolve symbol 'DrawingStencil'</c>, and the code it is about under it.</summary>
      public void AppendTo(StringBuilder text)
      {
         text.Append($"  {Line}:{Column} {Severity}: {Message}\n");
         if(Text != null)
            text.Append($"    {Text}\n");
      }
   }
}
