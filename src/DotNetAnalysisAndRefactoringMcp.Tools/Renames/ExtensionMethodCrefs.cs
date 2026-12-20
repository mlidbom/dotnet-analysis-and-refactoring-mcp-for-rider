#nullable enable
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.DeclaredElements;
using JetBrains.ReSharper.Psi.CSharp.Resolve;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Refactorings.Rename;
using JetBrains.ReSharper.Resources.Shell;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   Rider binds a cref to the generated static method. It omits the signature when the
///   new sname is still unique and uses long type spellings otherwise. Another overload
///   renamed in the same batch can then make the first cref ambiguous.
/// </summary>
sealed class ExtensionMethodCrefs
{
   readonly IMethodDeclaration _declaration;
   readonly List<Comment> _comments;

   ExtensionMethodCrefs(IMethodDeclaration declaration, IEnumerable<ICSharpDocCommentReference> references)
   {
      _declaration = declaration;
      _comments = [.. references.GroupBy(it => (IDocCommentNode)it.CommentNode).Select(it => new Comment(it))];
   }

   public static ExtensionMethodCrefs? Capture(IDeclaredElement? element, ReferencesStore references)
   {
      if(element is not IMethod || ExtensionBlockMember.AsDeclared(element) is not ICSharpExtensionMemberWithSecondaryMember method) return null;
      var generated = method.SecondaryMember;
      var crefs = references.GetElementReferences(generated).OfType<ICSharpDocCommentReference>()
                            .Where(it => it is IDocCRefElement && generated.Equals(it.Resolve().DeclaredElement)).ToList();
      return crefs.Count > 0 && method.GetDeclarations().OfType<IMethodDeclaration>().FirstOrDefault() is {} declaration
                ? new(declaration, crefs)
                : null;
   }

   public void PreserveSignatures()
   {
      using var writing = WriteLockCookie.Create();
      var identifier = _declaration.NameIdentifier.GetText();
      foreach(var comment in _comments) comment.RestoreWith(identifier);
   }

   /// <summary>
   ///   Rebinding replaces the comment token inside the same block. Apply all identifier edits
   ///   in that token together, from right to left in its original text.
   /// </summary>
   sealed class Comment
   {
      readonly ICSharpDocCommentBlock _block;
      readonly int _index;
      readonly string _original;
      readonly List<(int Start, int Length)> _identifiers = [];

      public Comment(IGrouping<IDocCommentNode, ICSharpDocCommentReference> references)
      {
         var comment = references.Key;
         _block = (ICSharpDocCommentBlock)references.First().GetTreeNode();
         _index = _block.DocComments.IndexOf(comment);
         _original = comment.GetText();
         foreach(var reference in references)
         {
            var range = reference.GetTreeTextRange();
            _identifiers.Add((range.StartOffset - comment.GetTreeStartOffset(), range.Length));
         }
      }

      public void RestoreWith(string identifier)
      {
         var comment = _block.DocComments[_index];
         var expected = _original;
         foreach(var (start, length) in _identifiers.OrderByDescending(it => it.Start))
            expected = expected.Remove(start, length).Insert(start, identifier);
         if(comment.GetText() != expected)
            comment.ReplaceBy((IDocCommentNode)comment.GetTokenType().Create(expected));
      }
   }
}
