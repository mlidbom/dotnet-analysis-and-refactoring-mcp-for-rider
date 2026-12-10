#nullable enable
using System.Collections.Generic;
using System.Linq;
using JetBrains.Application.DataContext;
using JetBrains.Application.Progress;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.DataContext;
using JetBrains.ReSharper.Feature.Services.Refactorings;
using JetBrains.ReSharper.Feature.Services.Refactorings.Specific.Rename;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.DataContext;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Refactorings.RenameNamespace;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   Rider's Rename Namespace, run with no dialog: ReSharper's <see cref="RenameNamespaceWorkflow"/>, which renames a
///   namespace's declarations, and so the namespaces nested in it, and every reference to them, such as a using
///   directive or a qualified name, across the solution. It moves no file, and renames no folder or project.
/// </summary>
/// <remarks>
///   <para>
///     ReSharper renames a namespace by a workflow of its own, not by the <see cref="HeadlessRenameWorkflow"/>'s, whose
///     factories refuse a namespace "as of an unsupported language". Until 2026-12-02 <c>rename_symbol</c> refused every
///     namespace so, and a haigent renaming ClaudeTooling's Session to Aigent faced hundreds of moves of single types.
///   </para>
///   <para>
///     Rider sets the workflow up from the data of its UI, the namespace and a <see cref="RenameNamespaceDataProvider"/>
///     with the new name, which this gives it in a data context of its own. The caller opens the PSI transaction, as for
///     the <see cref="HeadlessRenameWorkflow"/>, which a real rename commits.
///   </para>
///   <para>
///     A preview doesn't run the refactoring: it predicts the files from the refactoring's search
///     (<see cref="PredictTheFiles"/>), and an error conflict refuses the rename before it runs, so that no rename of a
///     namespace is rolled back. The refactoring updates ReSharper's symbol cache inside the transaction, where the
///     renamed namespace and those nested in it lose every declaration. ReSharper rolls the symbol cache back a file at
///     a time, and gives some files' declarations the namespace object they remember, which it holds weakly, and others
///     a new one: the namespace ends up split between two objects, and lists only some of its files. Until 2026-12-10 a
///     preview ran the refactoring and rolled it back, and the rename that followed changed only the files the namespace
///     still listed: a move of a namespace left two nested namespaces' declarations behind
///     (specifications-no-longer-named-contracts, 2026-12-09), and another changed one file of five.
///   </para>
/// </remarks>
sealed class HeadlessNamespaceRename : IHeadlessRename
{
   /// <summary>Collects the conflicts ReSharper's refactoring finds, which the plain <see cref="RefactoringDriver"/> discards.</summary>
   readonly RefactoringDriverWithConflicts _driver = new(new RefactoringDriverStorage());

   readonly INamespace _renamed;

   /// <summary>
   ///   ReSharper's refactoring, run in the steps of its <c>Execute</c>: its search and its conflicts by
   ///   <see cref="FindTheRenames"/>, its edit by <see cref="RenameTheCode"/>.
   /// </summary>
   readonly RenameNamespaceRefactoring _refactoring;

   HeadlessNamespaceRename(RenameNamespaceWorkflow workflow, INamespace renamed)
   {
      _renamed = renamed;
      _refactoring = (RenameNamespaceRefactoring)workflow.CreateRefactoring(_driver);
   }

   /// <summary>
   ///   A rename of <paramref name="renamed"/> to <paramref name="newName"/>, which lasts as long as
   ///   <paramref name="lifetime"/>; null when ReSharper's workflow isn't available for it, as for a namespace that a
   ///   referenced assembly has types in too.
   /// </summary>
   public static HeadlessNamespaceRename? Of(ISolution solution, INamespace renamed, string newName, Lifetime lifetime)
   {
      var workflow = new RenameNamespaceWorkflow(solution, "DotNetAnalysisAndRefactoringMcp.RenameNamespace");
      var context = solution.GetComponent<DataContexts>().CreateWithDataRules(lifetime, DataRulesFor(solution, renamed, newName));
      return workflow.Initialize(context) ? new HeadlessNamespaceRename(workflow, renamed) : null;
   }

   /// <summary>
   ///   The new qualified name of <paramref name="renamed"/>: <paramref name="newName"/> in its place in the containing
   ///   namespace, or as given when it is qualified itself, which may move the namespace into another.
   /// </summary>
   public static string QualifiedNewName(INamespace renamed, string newName)
   {
      if(newName.Contains(".")) return newName;
      var containing = renamed.GetContainingNamespace();
      return containing.IsRootNamespace ? newName : $"{containing.QualifiedName}.{newName}";
   }

   /// <summary>
   ///   Searches the solution for the references to the namespace, and for the conflicts of its new name, such as a type
   ///   of the namespace that the namespace it moves into has too: ReSharper's search before it renames, which changes
   ///   nothing.
   /// </summary>
   public void FindTheRenames()
   {
      using var progress = NullProgressIndicator.Create();
      _refactoring.SearchReferences(progress);
      foreach(var conflict in _refactoring.GetConflictSearcher().SearchConflicts(progress, false).Conflicts)
         _driver.AddConflict(conflict);
   }

   /// <summary>Never: the namespace itself is to be renamed.</summary>
   public bool FoundNothingToRename => false;

   /// <summary>
   ///   The files the refactoring rewrites: those that declare the namespace or one nested in it, and those that refer
   ///   to it, which <see cref="FindTheRenames"/> found.
   /// </summary>
   public PredictedFiles PredictTheFiles()
   {
      HashSet<IPsiSourceFile> files = [.. _renamed.GetSourceFiles(), .. FilesThatReferToIt];
      return new([.. files], "Its files are predicted from the namespace's declarations and the references to it, not from a run of the rename.");
   }

   /// <summary>The files of the references to the namespace that <see cref="FindTheRenames"/> found.</summary>
   IEnumerable<IPsiSourceFile> FilesThatReferToIt =>
      _refactoring.References.SelectMany(it => it.Value).Select(it => it.GetReference()?.GetTreeNode().GetSourceFile()).OfType<IPsiSourceFile>();

   /// <summary>
   ///   Renames the declarations and the references, in the PSI transaction the caller opened: true, as ReSharper's
   ///   refactoring reports no failure.
   /// </summary>
   public bool RenameTheCode()
   {
      using var progress = NullProgressIndicator.Create();
      _refactoring.DoRefactoring(progress);
      return true;
   }

   /// <summary>The conflicts <see cref="FindTheRenames"/> found.</summary>
   public RenameConflicts ReadTheConflicts() => new(_driver);

   /// <summary>None: Rider's Rename Namespace renames no file or folder.</summary>
   public FilesNamedAfterTheRenamedTypes RenameTheFiles() => new([], []);

   static IList<IDataRule> DataRulesFor(ISolution solution, INamespace renamed, string newName)
   {
      const string source = "DotNetAnalysisAndRefactoringMcp.RenameNamespace";
      ICollection<IDeclaredElement> elements = [renamed];
      return DataRules.AddRule(source, PsiDataConstants.DECLARED_ELEMENTS, elements)
                      .AddRule(source, ProjectModelDataConstants.SOLUTION, solution)
                      .AddRule(source, RenameRefactoringService.RenameDataProvider,
                               new RenameNamespaceDataProvider(renamed, QualifiedNewName(renamed, newName)));
   }
}
