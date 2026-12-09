#nullable enable
using System.Collections.Generic;
using JetBrains.Application.DataContext;
using JetBrains.Application.Progress;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.DataContext;
using JetBrains.ReSharper.Feature.Services.Refactorings;
using JetBrains.ReSharper.Feature.Services.Refactorings.Specific.Rename;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.DataContext;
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
///     the <see cref="HeadlessRenameWorkflow"/>, which a real rename commits and a dry run rolls back.
///   </para>
/// </remarks>
sealed class HeadlessNamespaceRename : IHeadlessRename
{
   /// <summary>Collects the conflicts ReSharper's refactoring finds, which the plain <see cref="RefactoringDriver"/> discards.</summary>
   readonly RefactoringDriverWithConflicts _driver = new(new RefactoringDriverStorage());

   readonly RenameNamespaceWorkflow _workflow;

   HeadlessNamespaceRename(RenameNamespaceWorkflow workflow) => _workflow = workflow;

   /// <summary>
   ///   A rename of <paramref name="renamed"/> to <paramref name="newName"/>, which lasts as long as
   ///   <paramref name="lifetime"/>; null when ReSharper's workflow isn't available for it, as for a namespace that a
   ///   referenced assembly has types in too.
   /// </summary>
   public static HeadlessNamespaceRename? Of(ISolution solution, INamespace renamed, string newName, Lifetime lifetime)
   {
      var workflow = new RenameNamespaceWorkflow(solution, "DotNetAnalysisAndRefactoringMcp.RenameNamespace");
      var context = solution.GetComponent<DataContexts>().CreateWithDataRules(lifetime, DataRulesFor(solution, renamed, newName));
      return workflow.Initialize(context) ? new HeadlessNamespaceRename(workflow) : null;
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

   /// <summary>Nothing: ReSharper's refactoring finds the references as it renames.</summary>
   public void FindTheRenames() {}

   /// <summary>Never: the namespace itself is to be renamed.</summary>
   public bool FoundNothingToRename => false;

   /// <summary>
   ///   Renames the declarations and the references, in the PSI transaction the caller opened. Whether ReSharper's
   ///   refactoring reports that it succeeded.
   /// </summary>
   public bool RenameTheCode()
   {
      using var progress = NullProgressIndicator.Create();
      return _workflow.CreateRefactoring(_driver).Execute(progress);
   }

   /// <summary>The conflicts <see cref="RenameTheCode"/> found, read now: inside its transaction, before a rollback.</summary>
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
