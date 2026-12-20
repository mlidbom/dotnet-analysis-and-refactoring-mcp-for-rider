using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DotNetAnalysisAndRefactoringMcp.Renames;
using DotNetAnalysisAndRefactoringMcp.Renames.Batches;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Feature.Services.Refactorings.Specific.Rename;
using JetBrains.ReSharper.Psi;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   <c>rename_symbol</c>: a safe, semantic, solution-wide rename. It runs as Rider runs its Rename
///   (<see cref="IMcpMainThreadTool"/>): on the R# main thread, under a read lock, documents committed, in a PSI
///   transaction of its own, an <see cref="EditTransaction"/>, which a real rename commits and a dry run rolls back.
/// </summary>
/// <remarks>
///   ReSharper's own Rename does the work, run with no dialog: <see cref="HeadlessRenameWorkflow"/>. Its answer is the
///   <see cref="RenameOutcome"/>'s. A call's <c>renames</c> are a <see cref="RenameBatch"/>.
/// </remarks>
public class RenameSymbolTool : IMcpMainThreadTool, IMcpEditBatchTool, IFileDestinations
{
   readonly ISolution _solution;

   public RenameSymbolTool(ISolution solution) => _solution = solution;

   IReadOnlyCollection<string> IFileDestinations.DestinationFolders(JObject arguments) => FoldersOf(Resolve(arguments).Named);

   /// <summary>A type's files keep their folders through every rename of a batch, even when their paths change.</summary>
   internal static IReadOnlyCollection<string> FoldersOf(IDeclaredElement target)
   {
      if(target is not ITypeElement type) return [];
      var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach(var file in type.GetSourceFiles())
         if(GeneratedFile.Of(file) == null) folders.Add(file.GetLocation().Directory.FullPath);
      return folders;
   }

   bool IMcpEditBatchTool.IsABatch(JObject arguments) => arguments["renames"] != null;

   Task<object> IMcpEditBatchTool.RunTheBatch(JObject arguments, McpToolExecution execution, BatchTimeBudget time, Func<IBatchedEdit, Task<object>> asACallOfItsOwn) =>
      new RenameBatch(_solution, this, arguments).Run(execution, time, asACallOfItsOwn);

   public string Name => "rename_symbol";
   public ToolAnnotations Annotations => ToolAnnotations.SolutionEdit;

   public string Description =>
      "Safely rename a code symbol (class, method, property, field, parameter, local, type parameter, etc.) " +
      "and all of its references across the entire solution. This is a semantic rename: it " +
      "updates real usages, not text matches. It follows what Rider's Rename follows: a member's interface " +
      "implementations and overrides; the doc comments' <see cref>, <paramref> and <typeparamref> tags that name the " +
      "symbol; a positional record's property with its parameter; and a type's file named after it, which is renamed " +
      "with it. A namespace, given by the position of its name in a namespace declaration, is renamed as Rider's Rename " +
      "Namespace does: its declarations, the namespaces nested in it, and the using directives and qualified names, " +
      "moving no file or folder; a qualified 'newName' moves it into another namespace. A named tuple element, such as " +
      "Name in (bool Found, string? Name), is renamed from the position of its name in its tuple type or where code " +
      "reads it, with the code that reads it. Rename an anonymous property at a read or its declaration. In new { x.Name } " +
      "the position on Name renames the projected property and preserves x.Name. " +
      "A parameter rename includes the same position throughout the member's " +
      "hierarchy by default. Set renameParameterInHierarchy to false for just that declaration and its usages. " +
      "Provide either a symbolName (e.g. 'MyClass' or 'Namespace.MyClass') or a file path with position " +
      "(line/column), plus the required 'newName'. Returns any conflicts the refactoring detected, and the files it " +
      "changed, saved before it answers. A rename or preview warns of unresolved code usages of the old name to check by hand. " +
      "Set 'dryRun' to true to preview conflicts and affected files WITHOUT " +
      "modifying any code or renaming any file. A rename with an error conflict, such as a usage ReSharper can't " +
      "update correctly or a protected member it would hide, is not applied unless 'applyDespiteConflicts' is true. " +
      "An unsafe change of receiver or virtual dispatch rolls back even then. " +
      $"Pass 1 to {RenameBatch.MaximumSize} items in 'renames' for a batch. Use positions and symbolNames from before the first edit. " +
      "Each item reports its result in order, including when an earlier item already renamed the requested tuple label. " +
      "A conflict refuses only its item. Set dryRun and applyDespiteConflicts on the whole call. " +
      "Disk synchronization and saving run for each edit. A batch starts renames for about 40 seconds, to answer before the MCP client " +
      "gives up: each rename it didn't start says so, with the item to send it again as, at its position after the earlier renames.";

   static object RenameParameterInHierarchyOption => new
   {
      type = "boolean",
      description = "Rename the parameter at the same position in interface members, implementations, base members and overrides, even when spelled differently. Compiled members stay unchanged. Set false for only the selected declaration and its usages. Defaults to true. A batch item can override the call's setting."
   };

   public object InputSchema => new
                                {
                                   type = "object",
                                   properties = new
                                                {
                                                   symbolName = new { type = "string", description = "Symbol name to rename (e.g. 'MyClass', 'Namespace.MyClass', 'MyClass.MyMethod'). Alternative to filePath+line+column." },
                                                   kind = new { type = "string", description = "Filter by symbol kind when using symbolName: 'type', 'method', 'property', 'field', 'event'. Helps disambiguate when multiple symbols share a name." },
                                                   filePath = new { type = "string", description = "Absolute path to the file containing the symbol" },
                                                   line = new { type = "integer", description = "1-based line number of the symbol" },
                                                   column = new { type = "integer", description = "1-based column number of the symbol" },
                                                   newName = new { type = "string", description = "The new name for the symbol (required)." },
                                                   renameParameterInHierarchy = RenameParameterInHierarchyOption,
                                                   renames = new
                                                             {
                                                                type = "array",
                                                                minItems = 1,
                                                                maxItems = RenameBatch.MaximumSize,
                                                                items = new
                                                                        {
                                                                           type = "object",
                                                                           additionalProperties = false,
                                                                           properties = new
                                                                                        {
                                                                                           symbolName = new { type = "string" },
                                                                                           kind = new { type = "string" },
                                                                                           filePath = new { type = "string" },
                                                                                           line = new { type = "integer" },
                                                                                           column = new { type = "integer" },
                                                                                           newName = new { type = "string" },
                                                                                           renameParameterInHierarchy = RenameParameterInHierarchyOption
                                                                                        },
                                                                           required = new[] { "newName" }
                                                                        }
                                                             },
                                                   dryRun = new { type = "boolean", description = "When true, detect conflicts and report affected files WITHOUT applying any changes. Default: false." },
                                                   applyDespiteConflicts = new { type = "boolean", description = "Apply the rename even when ReSharper reports error conflicts, which leave usages it couldn't update correctly to fix by hand. Default: false." }
                                                },
                                };

   public object Execute(JObject arguments)
   {
      var (named, error) = Resolve(arguments);
      return error ?? Rename(named, arguments);
   }

   internal (IDeclaredElement Named, object Error) Resolve(JObject arguments)
   {
      var newName = arguments["newName"]?.ToString();
      if(string.IsNullOrWhiteSpace(newName))
         return (null, new { error = "'newName' is required and must be a non-empty string." });

      return PsiHelpers.ResolveFromArgs(
         _solution,
         arguments["symbolName"]?.ToString(),
         arguments["kind"]?.ToString(),
         arguments["filePath"]?.ToString(),
         arguments["line"]?.Value<int>() ?? 0,
         arguments["column"]?.Value<int>() ?? 0,
         RenameRequest.TargetAt);
   }

   internal object Rename(IDeclaredElement named, JObject arguments, BatchRenameTargets targets = null)
   {
      var request = new RenameRequest(named, arguments["newName"].ToString(), isADryRun: arguments["dryRun"]?.Value<bool>() ?? false,
                                      appliesDespiteConflicts: arguments["applyDespiteConflicts"]?.Value<bool>() ?? false,
                                      renameParameterInHierarchy: arguments["renameParameterInHierarchy"]?.Value<bool>() ?? true);
      if(request.KeepsTheName)
         return $"{request.Symbol} is named {request.NewName} already: nothing to rename.";

      if(request.Hierarchy?.Error is {} error)
         return new { error };

      if(named is INamedTupleComponent)
         return RenameTupleElement(request, arguments, targets);

      var declaredElement = TheElementARenameStartsFrom(named);
      if(declaredElement == null)
         return new { error = $"Symbol '{request.OldName}' cannot be renamed: ReSharper finds no element for its rename to start from." };

      if(declaredElement is INamespace @namespace)
      {
         using var namespaceContext = CompilationContexts.For(@namespace);
         return Rename(request, lifetime => HeadlessNamespaceRename.Of(_solution, @namespace, request.NewName, lifetime), targets);
      }

      // Every factory that applies to the element, as Rider asks: until 2026-12-02 only the generic one.
      var availability = RenameRefactoringService.Instance.CheckRenameAvailability(declaredElement);
      if(availability != RenameAvailabilityCheckResult.CanBeRenamed)
         return new { error = $"Symbol '{request.OldName}' cannot be renamed: {availability}." };

      var source = declaredElement is IAnonymousTypeProperty && arguments["filePath"]?.ToString() is {} path
                      ? PsiHelpers.GetSourceFile(_solution, path)
                      : declaredElement.GetSourceFiles().FirstOrDefault();
      if(source?.ResolveContext == null)
         return new { error = $"Symbol '{request.OldName}' has no source file; only source-defined symbols can be renamed." };

      using var context = CompilationContexts.For(source);
      return Rename(request, lifetime => HeadlessRenameWorkflow.Of(_solution, declaredElement, request, lifetime), targets);
   }

   /// <summary>
   ///   Renames a named tuple element from where <paramref name="arguments"/> put the caret:
   ///   ReSharper renames one from a reference to it, which a name can't give (<see cref="HeadlessTupleElementRename"/>).
   /// </summary>
   object RenameTupleElement(RenameRequest request, JObject arguments, BatchRenameTargets targets)
   {
      var filePath = arguments["filePath"]?.ToString();
      var line = arguments["line"]?.Value<int>() ?? 0;
      var column = arguments["column"]?.Value<int>() ?? 0;
      var file = string.IsNullOrEmpty(filePath) || line <= 0 || column <= 0 ? null : PsiHelpers.ResolveFile(_solution, filePath).SourceFile;
      if(file == null)
         return new { error = $"{request.Symbol} is renamed from where its name is written: give filePath, line and column, in its tuple type or where code reads it." };

      using var compilationContext = CompilationContexts.For(file);
      var reference = PsiHelpers.ReferenceAt(file, line, column, HeadlessTupleElementRename.CanRenameFrom);
      return reference == null
                ? new { error = $"Rider can't rename {request.Symbol} from {line}:{column}: give the position of its name in its tuple type." }
                : Rename(request, lifetime => HeadlessTupleElementRename.Of(_solution, reference, request.NewName, lifetime), targets);
   }

   /// <summary>
   ///   Renames the target of <paramref name="request"/> with the rename of Rider's that
   ///   <paramref name="headlessRename"/> sets up for a lifetime, and answers with the <see cref="RenameOutcome"/>.
   /// </summary>
   object Rename(RenameRequest request, Func<Lifetime, IHeadlessRename> headlessRename, BatchRenameTargets targets)
   {
      using var lifetime = new LifetimeDefinition();
      if(headlessRename(lifetime.Lifetime) is not {} workflow)
         return new { error = $"Rider's rename isn't available for {request.Symbol}, as for a namespace that a referenced assembly has types in too." };

      bool renamedTheCode;
      RenameOutcome outcome;
      using(var transaction = EditTransaction.Begin(_solution.GetPsiServices(), "DotNetAnalysisAndRefactoringMcp.rename_symbol", request.IsADryRun))
      {
         transaction.Run(workflow.FindTheRenames);
         if(workflow.FoundNothingToRename)
            return new { error = $"No applicable renames were produced for '{request.OldName}'." };

         if(TheAnswerBeforeItRuns() is {} answer)
            return answer;

         var tupleElements = ImplicitlyNamedTupleElements.Before(_solution, request.OldNames);
         renamedTheCode = transaction.Run(workflow.RenameTheCode);
         transaction.Run(tupleElements.KeepOnlyLabelsReadByCode);
         var conflicts = workflow.ReadTheConflicts();
         var changedFiles = transaction.ChangedFiles;
         outcome = new RenameOutcome(request, conflicts, changedFiles, tupleElements, SolutionRoot.Of(_solution));
         if(outcome.IsRefused)
            return outcome.Refused();
         if(!request.IsADryRun && changedFiles.Count == 0)
            return $"Didn't rename {request}. Rider's rename changed no source file. Try the declaration or the expression that supplies the value.";
         if(!request.IsADryRun && transaction.Run(() => conflicts.Hidden.CorrectCasts(transaction)) is {} unsafeCast)
            return $"Didn't rename {request}. {unsafeCast} The rename was rolled back.";
         if(!request.IsADryRun) targets?.RememberPositionsBeforeCommit(request);
         transaction.Complete();
      }

      // A dry run's transaction rolled back as it ended; a real rename's committed.
      if(request.IsADryRun) return outcome.Previewed(UsagesLeftBehind.InCode(_solution, request));
      if(!renamedTheCode) return outcome.NotCompleted();
      var files = workflow.RenameTheFiles();
      string[] notes = [.. CrefsLeftBehind.After(_solution, request.OldName).Lines(), .. UsagesLeftBehind.InCode(_solution, request)];
      return files.Answer(completed => outcome.Applied(completed, notes), targets == null ? null : targets.Follow);

      // The answer of a rename that predicts its files (IHeadlessRename.PredictTheFiles), to a preview or for an error
      // conflict, given before it runs: its transaction, which changed nothing, has nothing to roll back. Null for one
      // that runs.
      string TheAnswerBeforeItRuns()
      {
         if(workflow.PredictTheFiles() is not {} predicted) return null;
         var predictedOutcome = new RenameOutcome(request, workflow.ReadTheConflicts(), predicted, SolutionRoot.Of(_solution));
         return request.IsADryRun ? predictedOutcome.Previewed(UsagesLeftBehind.InCode(_solution, request))
              : predictedOutcome.IsRefused ? predictedOutcome.Refused()
              : null;
      }
   }

   /// <summary>
   ///   The element that a rename of <paramref name="named"/> renames first, as Rider's Rename has it: a positional
   ///   record's property is declared by the record's parameter, so renaming the property renames the parameter, which
   ///   renames the property with it. Most elements are their own.
   /// </summary>
   /// <remarks>
   ///   <para>
   ///     Until 2026-11-15 the tool renamed the element as named, and a positional record's property, which has no
   ///     declaration of its own, failed: "has no source file".
   ///   </para>
   ///   <para>
   ///     Null when one of ReSharper's <see cref="IPrimaryDeclaredElementForRenameProvider"/>s finds none to start from.
   ///   </para>
   /// </remarks>
   static IDeclaredElement TheElementARenameStartsFrom(IDeclaredElement named) =>
      RenameRefactoringService.Instance.GetPrimevalDeclaredElement(named, null);
}
