#nullable enable
using System.Collections.Generic;
using JetBrains.Application.DataContext;
using JetBrains.Application.Progress;
using JetBrains.Lifetimes;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.DataContext;
using JetBrains.ReSharper.Feature.Services.Refactorings;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.DataContext;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Refactorings.RenameTupleComponent;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   Rider's rename of a named tuple element, such as <c>Name</c> in <c>(bool Found, string? Name)</c>, run with no
///   dialog: ReSharper's <see cref="RenameTupleComponentWorkflow"/>, which renames the element where the tuple type
///   declares it and where code reads it, such as <c>lookedUp.Name</c>, following the type to where it is passed on.
/// </summary>
/// <remarks>
///   <para>
///     A tuple element is no declared element of the solution's: ReSharper resolves its name to a field of
///     <c>System.ValueTuple</c>, which its Rename refuses as of an unsupported language, and renames it by a workflow of
///     its own, which starts from a reference to the element, not from the element. Until 2026-12-03
///     <c>rename_symbol</c> refused every tuple element so, and the session-becomes-aigent haigent renamed one by a
///     text edit that the compiler checked.
///   </para>
///   <para>
///     Rider sets the workflow up from its caret's references and a <see cref="RenameTupleComponentDataProvider"/> with
///     the new name, which this gives it in a data context of its own. The caller opens the PSI transaction, as for the
///     <see cref="HeadlessRenameWorkflow"/>, which a real rename commits and a dry run rolls back.
///   </para>
/// </remarks>
sealed class HeadlessTupleElementRename : IHeadlessRename
{
   /// <summary>Collects the conflicts ReSharper's refactoring finds, which the plain <see cref="RefactoringDriver"/> discards.</summary>
   readonly RefactoringDriverWithConflicts _driver = new(new RefactoringDriverStorage());

   readonly RenameTupleComponentWorkflow _workflow;

   readonly ProjectedTuple? _projection;

   HeadlessTupleElementRename(RenameTupleComponentWorkflow workflow, ProjectedTuple? projection) =>
      (_workflow, _projection) = (workflow, projection);

   /// <summary>
   ///   A rename to <paramref name="newName"/> of the tuple element <paramref name="reference"/> names, which lasts as long
   ///   as <paramref name="lifetime"/>; null when ReSharper's workflow can't rename the element from it.
   /// </summary>
   public static HeadlessTupleElementRename? Of(ISolution solution, IReference reference, string newName, Lifetime lifetime)
   {
      var workflow = new RenameTupleComponentWorkflow(solution, "DotNetAnalysisAndRefactoringMcp.RenameTupleElement");
      var context = solution.GetComponent<DataContexts>().CreateWithDataRules(lifetime, DataRulesFor(solution, reference, newName));
      return workflow.Initialize(context) ? new HeadlessTupleElementRename(workflow, ProjectedTuple.At(reference, newName)) : null;
   }

   /// <summary>Whether <paramref name="reference"/> names a tuple element that ReSharper can rename from it.</summary>
   public static bool CanRenameFrom(IReference reference) =>
      reference.Resolve().DeclaredElement is INamedTupleComponent
   && RenameTupleComponentHelper.GetInstance(reference.GetTreeNode().Language).CanRename(reference);

   /// <summary>Nothing: ReSharper's refactoring finds the element's uses as it renames.</summary>
   public void FindTheRenames() {}

   /// <summary>Never: the element itself is to be renamed.</summary>
   public bool FoundNothingToRename => false;

   /// <summary>None: a preview runs the rename and rolls it back, and lists the files the run changed.</summary>
   public PredictedFiles? PredictTheFiles() => null;

   /// <summary>
   ///   Renames the element and its uses, in the PSI transaction the caller opened. Whether ReSharper's refactoring
   ///   reports that it succeeded.
   /// </summary>
   public bool RenameTheCode()
   {
      using var progress = NullProgressIndicator.Create();
      if(_projection is { StartsAtAUse: true }) return _projection.RenameAtLiteral(_driver, progress);
      if(!_workflow.CreateRefactoring(_driver).Execute(progress)) return false;
      _projection?.FollowReturnType();
      return true;
   }

   /// <summary>The conflicts <see cref="RenameTheCode"/> found, read now: inside its transaction, before a rollback.</summary>
   public RenameConflicts ReadTheConflicts() => new(_driver);

   /// <summary>None: no file is named after a tuple element.</summary>
   public FilesNamedAfterTheRenamedTypes RenameTheFiles() => new([], []);

   static IList<IDataRule> DataRulesFor(ISolution solution, IReference reference, string newName)
   {
      const string source = "DotNetAnalysisAndRefactoringMcp.RenameTupleElement";
      ICollection<IReference> references = [reference];
      return DataRules.AddRule(source, PsiDataConstants.REFERENCES, references)
                      .AddRule(source, ProjectModelDataConstants.SOLUTION, solution)
                      .AddRule(source, RenameTupleComponentDataProvider.DataConstant, new RenameTupleComponentDataProvider(newName));
   }
}
