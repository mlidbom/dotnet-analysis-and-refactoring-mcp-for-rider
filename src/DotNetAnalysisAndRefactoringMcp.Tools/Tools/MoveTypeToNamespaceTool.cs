#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DotNetAnalysisAndRefactoringMcp.Disk;
using JetBrains.Application.DataContext;
using JetBrains.Application.Progress;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.DataContext;
using JetBrains.ReSharper.Feature.Services.Refactorings;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Impl;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.CSharp.Util;
using JetBrains.ReSharper.Psi.DataContext;
using JetBrains.ReSharper.Psi.Files;
using JetBrains.ReSharper.Psi.Search;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Refactorings.Move.MoveToNamespace;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   move_type_to_namespace: ReSharper's Move to Another Namespace, headless, and what the rider MCP's tool of the same
///   name leaves undone: it checks that the declaration itself moved, and gives every file that calls the type's
///   extension methods the <c>using</c> it then needs.
/// </summary>
/// <remarks>
///   <para>
///     Driven as <see cref="RenameSymbolTool"/> drives rename: the workflow with a data provider in place of its page,
///     initialized from a data context of only the type and the solution, and the refactoring executed in a PSI
///     transaction of its own, temporary for a dry run.
///   </para>
///   <para>
///     A file left holding only types of the new namespace moves to that namespace's folder (<see cref="NamespaceFolders"/>):
///     on disk, once Rider has saved the edit (<see cref="FileMoves"/>). Until 2026-11-15 the file stayed, and the answer
///     said to git mv it.
///   </para>
/// </remarks>
public sealed class MoveTypeToNamespaceTool : IMcpMainThreadTool, IMcpFileMovingTool, IFileDestinations
{
   const string ActionId = "DotNetAnalysisAndRefactoringMcp.MoveToNamespace";

   readonly List<FileMove> _fileMoves = [];

   readonly ISolution _solution;

   public MoveTypeToNamespaceTool(ISolution solution) => _solution = solution;

   public string Name => "move_type_to_namespace";
   public ToolAnnotations Annotations => ToolAnnotations.SolutionEdit;

   public IReadOnlyList<FileMove> FileMoves => _fileMoves;

   public string Description =>
      "Move a type to another namespace, as ReSharper's Move to Another Namespace does: its declaration, and every " +
      "reference and using across the solution. Then checks that the declaration itself moved, and adds the using to " +
      "every file that calls the type's extension methods. A file that then holds only types of the new namespace moves to " +
      "the namespace's folder, which is made if missing. " +
      "The usings it leaves redundant: apply_suggestions with inspectionIds 'RedundantUsingDirective' and scope 'solution'. " +
      "Name the type by symbolName or position, and the namespace by newNamespace; dryRun previews the files.";

   public object InputSchema => new
                                {
                                   type = "object",
                                   properties = new
                                                {
                                                   symbolName = new { type = "string", description = "The type to move, e.g. 'MyClass' or 'Old.Namespace.MyClass'." },
                                                   filePath = new { type = "string", description = "File of the type's declaration, with line and column, instead of symbolName." },
                                                   line = new { type = "integer", description = "1-based line of the type's name." },
                                                   column = new { type = "integer", description = "1-based column of the type's name." },
                                                   newNamespace = new { type = "string", description = "The namespace to move it to (required)." },
                                                   dryRun = new { type = "boolean", description = "Report the files it would change, and change nothing. Default: false." }
                                                },
                                   required = new[] { "newNamespace" }
                                };

   IReadOnlyCollection<string> IFileDestinations.DestinationFolders(JObject arguments)
   {
      var ns = arguments["newNamespace"]?.ToString().Trim();
      if(string.IsNullOrEmpty(ns) || Resolve(arguments).Element is not ITypeElement type) return [];
      return [.. FilesWrittenByHandOf(type).Select(it => it.ToProjectFile()?.GetProject()).OfType<IProject>().Distinct()
                                          .Select(it => new NamespaceFolders(it).DirectoryFor(ns!)?.FullPath).OfType<string>()];
   }

   (IDeclaredElement Element, object Error) Resolve(JObject arguments) =>
      PsiHelpers.ResolveFromArgs(_solution, arguments["symbolName"]?.ToString(), "type", arguments["filePath"]?.ToString(),
                                 arguments["line"]?.Value<int>() ?? 0, arguments["column"]?.Value<int>() ?? 0);

   public object Execute(JObject arguments)
   {
      var newNamespace = arguments["newNamespace"]?.ToString().Trim();
      if(string.IsNullOrEmpty(newNamespace))
         return new { error = "'newNamespace' is required." };
      var dryRun = arguments["dryRun"]?.Value<bool>() ?? false;

      var (element, error) = Resolve(arguments);
      if(error != null) return error;
      if(element is not ITypeElement type)
         return new { error = $"'{element.ShortName}' is a {element.GetElementType().PresentableName}, not a type." };

      var oldNamespace = type.GetContainingNamespace().QualifiedName;
      if(oldNamespace == newNamespace)
         return new { applied = false, note = $"{type.ShortName} is in {newNamespace} already." };

      using var context = CompilationContexts.For(type);
      using var lifetime = Lifetime.Define(Lifetime.Eternal, ActionId);

      var workflow = new MoveToNamespaceWorkflow(_solution, ActionId) { WorkflowExecuterLifetime = lifetime.Lifetime };
      workflow.SetDataProvider(new TargetNamespace(newNamespace!));
      var rules = DataRules.AddRule(ActionId, PsiDataConstants.DECLARED_ELEMENTS, [type])
                           .AddRule(ActionId, ProjectModelDataConstants.SOLUTION, _solution);
      if(!workflow.Initialize(_solution.GetComponent<DataContexts>().CreateWithoutDataRules(lifetime.Lifetime, rules)))
         return new { error = $"{type.ShortName} can't be moved to another namespace: a nested type, a type parameter, or a declaration with errors." };
      var invalid = workflow.GetErrorMessageText(newNamespace!).Text;
      if(!string.IsNullOrEmpty(invalid))
         return new { error = invalid };

      var shortName = type.ShortName;
      var clrNameInItsNamespace = ClrNameInItsNamespace(type);
      var module = type.Module;
      var extensionCallers = ExtensionMethodCallers(type);
      var affected = FilesReferencing(type).Concat(extensionCallers).Concat(SourceFilesOf(type))
                                           .Select(GeneratedFile.NameOrPathOf).Distinct().OrderBy(it => it, StringComparer.Ordinal).ToList();

      var driver = new RefactoringDriverWithConflicts(new RefactoringDriverStorage());
      var psiServices = _solution.GetPsiServices();
      List<string> usingsAdded;
      List<string> madeFileScoped;
      List<IProjectFile> toMove;
      using(var transaction = EditTransaction.Begin(psiServices, ActionId, dryRun))
      {
         using var progress = NullProgressIndicator.Create();
         var executed = transaction.Run(() => workflow.CreateRefactoring(driver).Execute(progress), WhenTheMoveThrows(type));
         psiServices.Caches.Update();
         var moved = psiServices.Symbols.GetSymbolScope(module, true, true).GetTypeElementByCLRName(newNamespace + "." + clrNameInItsNamespace);
         if(!executed || moved == null)
            return new
                   {
                      error = $"The refactoring left {shortName}'s declaration in {oldNamespace}, so nothing was changed. " +
                              "This is the half-done move the rider MCP's tool sometimes reports as applied."
                   };

         usingsAdded = [.. extensionCallers.Where(it => AddUsing(it, newNamespace!)).Select(it => it.GetLocation().FullPath)];
         madeFileScoped = [.. FilesWrittenByHandOf(moved).Where(MakeFileScopedAsTheStyleHasIt).Select(it => it.GetLocation().FullPath)];
         toMove = [.. FilesWrittenByHandOf(moved).Where(it => HoldsOnlyTypesIn(it, newNamespace!)).Select(it => it.ToProjectFile()).Where(it => it != null)];
         transaction.Complete();
      }

      var root = SolutionRoot.Of(_solution);
      var answer = new StringBuilder();
      answer.Append(dryRun
                           ? $"Would move {shortName} from {oldNamespace} to {newNamespace} (dry run: nothing changed). Files it may change:"
                           : $"Moved {shortName} from {oldNamespace} to {newNamespace}. Files it may have changed:").Append('\n');
      foreach(var file in affected) answer.Append("  " + root.Relative(file)).Append('\n');
      if(usingsAdded.Count > 0)
      {
         answer.Append($"{(dryRun ? "Would add" : "Added")} using {newNamespace}; for the extension methods' callers in:").Append('\n');
         foreach(var file in usingsAdded) answer.Append("  " + root.Relative(file)).Append('\n');
      }
      if(madeFileScoped.Count > 0)
      {
         answer.Append($"{(dryRun ? "Would make" : "Made")} the namespace file-scoped again, as the solution's code style has it, in:").Append('\n');
         foreach(var file in madeFileScoped) answer.Append("  " + root.Relative(file)).Append('\n');
      }

      foreach(var conflict in driver.Conflicts)
         answer.Append("conflict: " + conflict.Description).Append('\n');
      if(toMove.Count == 0)
         answer.Append("The file wasn't moved: it holds types in other namespaces too.").Append('\n');
      foreach(var file in toMove)
         if(PlanTheMoveOf(file, newNamespace!, dryRun, root) is { Length: > 0 } line)
            answer.Append(line).Append('\n');
      return answer.ToString().TrimEnd();
   }

   /// <summary>
   ///   What the answer adds when ReSharper's Move throws, for a <paramref name="type"/> that a source generator writes part
   ///   of: that the Move fails so at times on such a type, and how to move it by hand. Nothing for any other type.
   /// </summary>
   /// <remarks>
   ///   ReSharper's Move rebinds the references in every part of the type, the generator's included, and threw an
   ///   <see cref="ArgumentOutOfRangeException"/> as it bound one: a reference's range lay past its document's text. The
   ///   generator's part matched its document as the Move began, so the likely cause, not verified, is that Rider takes in
   ///   the generator's new text for the part while the Move runs. Waiting until the generators were up to date before
   ///   the Move didn't help. Three moves of partial classes with a <c>[LibraryImport]</c> method failed so in agents' work
   ///   (2026-11-19, 2026-12-07, 2026-12-08), and in the sandbox one such move failed in each of a dozen tries in a row,
   ///   after two of four had moved it whole.
   /// </remarks>
   static string? WhenTheMoveThrows(ITypeElement type) =>
      SourceFilesOf(type).Select(GeneratedFile.Of).FirstOrDefault(it => it != null) is {} generated
         ? $"ReSharper's Move fails so at times on a type that a source generator writes part of, as {generated.Name} of {type.ShortName}: "
         + "try once more, or change its namespace by hand, and the usings of the files that use it."
         : null;

   /// <summary>
   ///   The CLR name of <paramref name="type"/>, a top-level type, without its namespace: its name, and a generic type's
   ///   arity after a backtick, such as <c>Shelf`1</c>.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-08 the check that the declaration moved looked a generic type up by its name alone, found nothing,
   ///   and refused every generic type's move as left behind.
   /// </remarks>
   static string ClrNameInItsNamespace(ITypeElement type) =>
      type.TypeParameters.Count == 0 ? type.ShortName : $"{type.ShortName}`{type.TypeParameters.Count}";

   /// <summary>
   ///   Where <paramref name="file"/> goes, now that it holds only types of <paramref name="ns"/>: to the namespace's
   ///   folder, as a <see cref="FileMove"/> of a real move, which the call makes once Rider has saved the edit, or as a
   ///   line of the answer, for a dry run or a file that stays.
   /// </summary>
   string PlanTheMoveOf(IProjectFile file, string ns, bool dryRun, SolutionRoot root)
   {
      var project = file.GetProject()!;
      var directory = new NamespaceFolders(project).DirectoryFor(ns);
      if(directory == null)
         return $"The file wasn't moved: {ns} isn't inside {project.Name}'s namespace, so it has no folder.";
      if(directory.Equals(file.Location.Directory))
         return "";

      var to = directory.Combine(file.Location.Name).FullPath;
      if(dryRun)
         return $"Would move the file to {root.Relative(to)}.";
      _fileMoves.Add(new FileMove(file.Location.FullPath, to));
      return "";
   }

   /// <summary>
   ///   Whether every type declared at the top of <paramref name="sourceFile"/> is in <paramref name="ns"/>, so that the
   ///   file belongs in that namespace's folder. A file that still holds a type of another namespace stays where it is.
   /// </summary>
   static bool HoldsOnlyTypesIn(IPsiSourceFile sourceFile, string ns)
   {
      if(sourceFile.GetDominantPsiFile<CSharpLanguage>() is not ICSharpFile file) return false;
      foreach(var declaration in file.Descendants<ICSharpTypeDeclaration>())
         if(declaration.GetContainingTypeDeclaration() == null && declaration.DeclaredElement?.GetContainingNamespace().QualifiedName != ns)
            return false;
      return true;
   }

   /// <summary>The C# files that call the type's extension methods, which the move gives no using.</summary>
   static List<IPsiSourceFile> ExtensionMethodCallers(ITypeElement type)
   {
      var files = new HashSet<IPsiSourceFile>();
      foreach(var method in type.Methods.Where(it => it.IsExtensionMethod))
         ReferenceSearch.Find(method, result =>
         {
            if(result is FindResultReference reference && reference.Reference.GetTreeNode().GetSourceFile() is {} file
                                                       && file.PrimaryPsiLanguage.Is<CSharpLanguage>() && GeneratedFile.Of(file) == null)
               files.Add(file);
            return FindExecution.Continue;
         });
      files.ExceptWith(SourceFilesOf(type));
      return [.. files];
   }

   /// <summary>
   ///   Makes the namespace of <paramref name="sourceFile"/> file-scoped, when the solution's code style prefers that and
   ///   the file can have it: one namespace, block-scoped, and nothing outside it. Whether it did.
   /// </summary>
   /// <remarks>
   ///   ReSharper's move puts the types of a file in block-scoped namespaces when they are in two, and leaves the blocks
   ///   once they're in one again, after the file's other types have moved there too. Until 2026-11-15 the tool left them
   ///   too: JAStudio's <c>IBackendDataLoader.cs</c>, whose interface and class moved one after the other. ReSharper's
   ///   own fix for its <c>ArrangeNamespaceBody</c> inspection converts it so.
   /// </remarks>
   static bool MakeFileScopedAsTheStyleHasIt(IPsiSourceFile sourceFile)
   {
      var declaration = (sourceFile.GetDominantPsiFile<CSharpLanguage>() as ICSharpFile)?.NamespaceDeclarationNodesEnumerable.SingleItem;
      if(declaration == null || !TheStyleHasItFileScoped(declaration)) return false;
      CSharpNamespaceUtil.ConvertToFileScoped(declaration);
      return true;

      static bool TheStyleHasItFileScoped(ICSharpNamespaceDeclaration declaration) =>
         !declaration.IsFileScoped && CSharpNamespaceUtil.CanChangeStyle(declaration) && CSharpNamespaceUtil.IsFileScopedNamespaceBodyStylePreferred(declaration);
   }

   static List<IPsiSourceFile> SourceFilesOf(IDeclaredElement element) => [.. element.GetSourceFiles()];

   /// <summary>
   ///   The files of <paramref name="type"/> that the tool may change after the move, as it makes a namespace file-scoped
   ///   or moves a file to its namespace's folder: those on disk, not a part a source generator writes.
   /// </summary>
   /// <remarks>
   ///   A source generator's part is Rider's copy, in memory, of what the generator wrote, which it writes anew for the
   ///   type's new namespace. Until 2026-12-11 the tool made such a part's namespace file-scoped, as the solution's style
   ///   had it, and ReSharper threw an <see cref="ArgumentOutOfRangeException"/> as it deleted the block's braces from the
   ///   part's document: every move, dry runs too, of Cloyt's <c>GitCommand</c>, a partial class with a
   ///   <c>[LibraryImport]</c> method, in a solution whose style is file-scoped.
   /// </remarks>
   static IEnumerable<IPsiSourceFile> FilesWrittenByHandOf(ITypeElement type) => SourceFilesOf(type).Where(it => GeneratedFile.Of(it) == null);

   static List<IPsiSourceFile> FilesReferencing(ITypeElement type)
   {
      var files = new HashSet<IPsiSourceFile>();
      ReferenceSearch.Find(type, result =>
      {
         if(result is FindResultReference reference && reference.Reference.GetTreeNode().GetSourceFile() is {} file)
            files.Add(file);
         return FindExecution.Continue;
      });
      return [.. files];
   }

   /// <summary>
   ///   Adds <c>using <paramref name="ns"/>;</c> unless the file has it, or is in that namespace or one inside it, where
   ///   the namespace's members are in scope already. Whether it added it.
   /// </summary>
   static bool AddUsing(IPsiSourceFile sourceFile, string ns)
   {
      if(sourceFile.GetDominantPsiFile<CSharpLanguage>() is not ICSharpFile file) return false;
      foreach(var declaration in file.Descendants<ICSharpNamespaceDeclaration>())
         if(declaration.QualifiedName == ns || declaration.QualifiedName.StartsWith(ns + ".", StringComparison.Ordinal))
            return false;
      foreach(var directive in file.Descendants<IUsingSymbolDirective>())
         if(directive.ImportedSymbolName?.QualifiedName == ns)
            return false;

      UsingUtil.AddImportTo(file, CSharpElementFactory.GetInstance(file).CreateUsingDirective(ns));
      return true;
   }

   sealed class TargetNamespace(string ns) : IMoveToNamespaceDataProvider
   {
      public string NewNamespace { get; } = ns;
   }
}
