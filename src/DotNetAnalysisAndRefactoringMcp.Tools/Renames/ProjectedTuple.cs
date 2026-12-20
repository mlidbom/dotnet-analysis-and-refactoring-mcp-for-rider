#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Application.Progress;
using JetBrains.ReSharper.Feature.Services.Refactorings;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Refactorings.ChangeType;
using JetBrains.ReSharper.Refactorings.CSharp.ChangeType;
using JetBrains.ReSharper.Refactorings.RenameTupleComponent;
using JetBrains.ReSharper.Resources.Shell;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   A LINQ selector supplying a tuple. For an inferred sequence, start at the literal so that
///   <c>var</c> still infers its type. For a declared return type, follow Rider's rename of that
///   type into the selector of the returned sequence.
/// </summary>
sealed class ProjectedTuple(ITupleComponent literal, INamedTupleComponent component, string newName, IReferenceExpression? use)
{
   readonly ITupleComponent _literal = literal;
   readonly INamedTupleComponent _component = component;
   readonly string _newName = newName;
   readonly IReferenceExpression? _use = use;

   public bool StartsAtAUse => _use != null;

   public static ProjectedTuple? At(IReference reference, string newName)
   {
      if(reference.Resolve().DeclaredElement is not INamedTupleComponent component) return null;
      var node = reference.GetTreeNode();
      var use = node as IReferenceExpression;
      var source = node switch
      {
         ITupleTypeComponent type when type.GetContainingNode<IMethodDeclaration>() is {} method &&
                                       method.TypeUsage.Contains(type) => ReturnedBy(method),
         IReferenceExpression { QualifierExpression: IReferenceExpression parameter }
            when parameter.Reference.Resolve().DeclaredElement is IParameter { ContainingParametersOwner: ILambdaExpression lambda }
              && lambda.GetContainingNode<IInvocationExpression>() is {} call => Receiver(call),
         _ => null
      };
      var tuple = Selector(source);
      if(tuple?.Components.ElementAtOrDefault(component.Index) is not {} label ||
         label.NamedTupleComponentReference?.Resolve().DeclaredElement is not INamedTupleComponent projected ||
         !NonStrictNamedTupleComponentComparer.Instance.Equals(projected, component)) return null;
      return new ProjectedTuple(label, component, newName, use);
   }

   static ICSharpExpression? ReturnedBy(IMethodDeclaration method)
   {
      if(method.ArrowClause is {} arrow) return arrow.Expression;
      if(method.Body == null) return null;
      ICSharpExpression? result = null;
      foreach(var statement in method.Body.Descendants().OfType<IReturnStatement>())
      {
         if(statement.GetContainingNode<ICSharpClosure>() != null) continue;
         if(result != null) return null;
         result = statement.Value;
      }
      return result;
   }

   static ITupleExpression? Selector(ICSharpExpression? source)
   {
      HashSet<ITreeNode> seen = [];
      while(source != null && seen.Add(source))
      {
         if(source is ICollectionExpression collection && collection.CollectionElements.Count == 1
         && collection.CollectionElements[0] is ISpreadElement spread)
         {
            source = spread.Collection;
            continue;
         }
         if(source is IReferenceExpression local && local.Reference.Resolve().DeclaredElement?.GetDeclarations().FirstOrDefault()
            is ILocalVariableDeclaration { IsVar: true, Initial: IExpressionInitializer initial })
         {
            source = initial.Value;
            continue;
         }
         if(source is not IInvocationExpression { InvokedExpression: IReferenceExpression method } call ||
            Receiver(call) is not {} receiver) return null;
         if(method.NameIdentifier.Name == "Select")
            return (call.Arguments.FirstOrDefault()?.Value as ILambdaExpression)?.BodyExpression as ITupleExpression;
         if(!PreservesElements(method.NameIdentifier.Name)) return null;
         source = receiver;
      }
      return null;
   }

   static bool PreservesElements(string method) =>
      method is "Where" or "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending"
             or "ToList" or "ToArray" or "AsEnumerable" or "Distinct" or "DistinctBy" or "Reverse"
             or "Take" or "TakeLast" or "TakeWhile" or "Skip" or "SkipLast" or "SkipWhile";

   static ICSharpExpression? Receiver(IInvocationExpression call) =>
      call.InvokedExpression is IReferenceExpression method &&
      method.Reference.Resolve().DeclaredElement is IMethod { ContainingType: {} owner } &&
      owner.GetClrName().FullName == "System.Linq.Enumerable"
         ? method.QualifierExpression : null;

   public bool RenameAtLiteral(IRefactoringDriver driver, IProgressIndicator progress)
   {
      var scope = CSharpChangeScopeHelper.GetContainingMemberDeclarationOrTopLevelCodeOrFile(_literal)
               ?? throw new InvalidOperationException("The selected tuple has no source scope.");
      var context = new RenameTupleComponentContext(_literal.GetPsiServices(), _component, _component.WithNewName(_newName), driver);
      context.ApplyChangesAndFixBrokenUsages(scope, [RenameLabel], progress);
      context.PostActions.ExecuteAll();
      if(_use?.Reference.Resolve().DeclaredElement is not INamedTupleComponent renamed || renamed.ShortName != _newName || renamed.Index != _component.Index)
         throw new InvalidOperationException("The selected tuple usage did not follow its literal.");
      return true;
   }

   public void FollowReturnType()
   {
      if(_literal.IsValid() && _literal.ExplicitComponentName == _component.ShortName) RenameLabel();
   }

   void RenameLabel()
   {
      using var writing = WriteLockCookie.Create();
      _literal.SetComponentName(_newName);
   }
}
