#nullable enable
using System.Linq;
using JetBrains.ReSharper.Feature.Services.Occurrences;
using JetBrains.ReSharper.Feature.Services.Refactorings.Conflicts;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   ReSharper reports a duplicate parameter across two lambdas in a single expression.
///   C# gives each lambda its own scope. Only disregard that conflict when the two scopes are disjoint.
/// </summary>
static class SiblingLambdaParameters
{
   public static bool CanShareTheName(IDeclaredElement? renamed, IConflict conflict) =>
      renamed is IParameter { ContainingParametersOwner: ILambdaExpression lambda }
   && conflict is Conflict { Type: ConflictType.SAME_NAME_CONFLICT } duplicate
   && OtherParameter(duplicate, lambda) is { ContainingParametersOwner: ILambdaExpression sibling } other
   && other.ShortName == renamed.ShortName
   && lambda != sibling && !lambda.Contains(sibling) && !sibling.Contains(lambda);

   static IParameter? OtherParameter(Conflict duplicate, ILambdaExpression lambda)
   {
      if(duplicate.GetOccurrences(null).ToArray() is not [RangeOccurrence occurrence]) return null;
      if(lambda.GetContainingFile() is not {} file || occurrence.SourceFile != file.GetSourceFile()) return null;
      var token = file.FindTokenAt(file.Translate(occurrence.GetDocumentRange().StartOffset));
      return token?.GetContainingNode<ILocalRegularParameterDeclaration>()?.DeclaredElement;
   }
}
