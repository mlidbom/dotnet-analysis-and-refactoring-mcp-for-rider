#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Feature.Services.Refactorings.Specific.Rename;
using JetBrains.ReSharper.Psi.CSharp.DeclaredElements;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.CSharp.Tree.Query;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Refactorings.Rename;
using JetBrains.ReSharper.Resources.Shell;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   References in later clauses resolve to query parameters and anonymous type properties.
///   <see cref="ReferencesStore"/> holds the references under those elements. Capture them before
///   the declaration changes, when <see cref="IQueryRangeVariable.RelatedDeclaredElements"/> still
///   returns the elements used as keys.
/// </summary>
/// <remarks>
///   Rider's inline rename edits the identifiers together. Binding a reference directly to the
///   range variable can leave it untouched. Copy the identifier that ReSharper gave the declaration
///   and verify the binding through <see cref="IQueryDeclaredElement.Declaration"/> before committing.
/// </remarks>
sealed class QueryRangeVariableUsages(IQueryRangeVariable variable, ReferencesStore references)
{
   readonly IQueryRangeVariableDeclaration _declaration = (IQueryRangeVariableDeclaration)variable.GetDeclarations().Single();
   readonly List<IReference> _usages = [.. variable.RelatedDeclaredElements.SelectMany(references.GetElementReferences).Distinct()];

   /// <summary>Preserve projected property and tuple element snames just as <see cref="AtomicRename"/> does.</summary>
   public void Rename(RenameHelperBase rename)
   {
      using var writing = WriteLockCookie.Create();
      foreach(var usage in _usages)
      {
         var expression = (IReferenceExpression)rename.TransformProjectedInitializer(usage).GetTreeNode();
         expression.SetNameIdentifier(_declaration.NameIdentifier.Copy());
         if(expression.Reference.Resolve().DeclaredElement is not IQueryDeclaredElement related || related.Declaration != _declaration)
            throw new InvalidOperationException($"Could not rebind range variable {_declaration.DeclaredName} in its query.");
      }
   }
}
