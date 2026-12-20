#nullable enable
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.Util;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>Rider can replace a complete type usage to rename one component. Find its siblings
///   in the same declaration before the transaction commits and the tree can be reparsed.</summary>
sealed class TupleLabelSite(IDeclaration owner, int ordinal, string label)
{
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

   public TextRange? AfterTypeReplacement()
   {
      if(!owner.IsValid()) return null;
      var index = 0;
      foreach(var component in owner.Descendants().OfType<ITupleTypeComponent>())
         if(index++ == ordinal) return component.ExplicitName == label ? component.NameIdentifier?.GetDocumentRange().TextRange : null;
      return null;
   }
}
