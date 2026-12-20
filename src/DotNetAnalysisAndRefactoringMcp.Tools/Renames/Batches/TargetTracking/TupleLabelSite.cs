#nullable enable
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.Util;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>Rider can replace a complete type usage to rename one component. Find each label
///   in the same declaration before the transaction commits and the tree can be reparsed.
///   A change that propagated from another declaration can already have renamed this label.</summary>
sealed class TupleLabelSite(IDeclaration owner, int ordinal, string label)
{
   readonly IDeclaration _owner = owner;
   readonly int _ordinal = ordinal;
   readonly string _label = label;

   public static TupleLabelSite? At(ITreeNode? token)
   {
      if(token?.Parent is not ITupleTypeComponent { ExplicitName: {} name } component ||
         component.GetContainingNode<IDeclaration>() is not {} declaration) return null;
      var index = 0;
      foreach(var other in declaration.Descendants().OfType<ITupleTypeComponent>())
      {
         if(other == component) return new TupleLabelSite(declaration, index, name);
         index++;
      }
      return null;
   }

   public (TextRange Range, bool Renamed)? AfterTypeReplacement(RenameRequest request)
   {
      if(!_owner.IsValid()) return null;
      var index = 0;
      foreach(var component in _owner.Descendants().OfType<ITupleTypeComponent>())
      {
         if(index++ != _ordinal) continue;
         if(component.NameIdentifier is not {} identifier) return null;
         var range = identifier.GetDocumentRange().TextRange;
         if(component.ExplicitName == _label) return (range, false);
         if(_label == request.OldName && component.ExplicitName == request.NewName) return (range, true);
         return null;
      }
      return null;
   }
}
