#nullable enable
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Resolve;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Refactorings.Rename;
using JetBrains.ReSharper.Resources.Shell;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   The crefs to the methods a rename renames that their authors wrote with a parameter list, kept as they spelled
///   them: of <c>IKiln.FireAt(int, Glaze)</c> only <c>FireAt</c> changes.
/// </summary>
/// <remarks>
///   ReSharper rebinds such a cref by the new sname alone while that sname is unique, and drops its parameter list; where
///   the sname isn't unique, it writes the types out in full. Renaming the next overload to the same sname then left the
///   first cref ambiguous: in Compze.DbPool and Compze.Threading on 2026-12-20, and before that for C# 14 extension
///   methods, whose crefs bind to the generated static method. A cref written without a parameter list stays as
///   ReSharper binds it, which adds one only where the new sname would be ambiguous.
/// </remarks>
sealed class MethodCrefs
{
   readonly IMethodDeclaration _declaration;
   readonly List<Comment> _comments;

   MethodCrefs(IMethodDeclaration declaration, List<Comment> comments)
   {
      _declaration = declaration;
      _comments = comments;
   }

   /// <summary>
   ///   The crefs to keep of the rename that <paramref name="model"/> has found, read before it runs. Null when it renames
   ///   no method, or no cref to one has a parameter list.
   /// </summary>
   public static MethodCrefs? Capture(RenameDataModel model)
   {
      if(model.InitialDeclaredElement is not IMethod initial
      || ExtensionBlockMember.AsDeclared(initial).GetDeclarations().OfType<IMethodDeclaration>().FirstOrDefault() is not {} declaration)
         return null;
      List<Comment> comments = [.. RenamedMethods(model).SelectMany(it => ExtensionBlockMember.FormsOf(it))
                                                        .SelectMany(it => model.ReferencesStore.GetElementReferences(it))
                                                        .OfType<ICSharpDocCommentReference>()
                                                        .Where(it => it is IDocCRefElement)
                                                        .Distinct()
                                                        .GroupBy(it => (IDocCommentNode)it.CommentNode)
                                                        .Select(it => new Comment(it))
                                                        .Where(it => it.HasACrefWithAParameterList)];
      return comments.Count > 0 ? new(declaration, comments) : null;
   }

   /// <summary>Gives the crefs back their authors' spelling, with the method's new identifier: inside the rename's transaction.</summary>
   public void PreserveSignatures()
   {
      using var writing = WriteLockCookie.Create();
      var identifier = _declaration.NameIdentifier.GetText();
      foreach(var comment in _comments) comment.RestoreWith(identifier);
   }

   /// <summary>Every method the rename renames: an interface's method and its implementations, a base and its overrides.</summary>
   static IEnumerable<IMethod> RenamedMethods(RenameDataModel model) =>
      model.AllRenames.Renames.SelectMany(it => new[] { it.PrimaryDeclaredElement }.Concat(it.SecondaryDeclaredElements ?? []))
           .OfType<IMethod>()
           .Distinct();

   /// <summary>
   ///   One comment token's crefs to the renamed methods. Rebinding replaces the token inside the same block, so all
   ///   identifier edits in it are applied together, from right to left in its original text.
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

      /// <summary>
      ///   Whether one of its crefs has a parameter list, which ReSharper would drop or spell out: the token is then kept
      ///   whole, its crefs without one included, which ReSharper renames in it as well.
      /// </summary>
      public bool HasACrefWithAParameterList => _identifiers.Any(it => ParameterListFollows(it.Start + it.Length));

      public void RestoreWith(string identifier)
      {
         var comment = _block.DocComments[_index];
         var expected = _original;
         foreach(var (start, length) in _identifiers.OrderByDescending(it => it.Start))
            expected = expected.Remove(start, length).Insert(start, identifier);
         if(comment.GetText() != expected)
            comment.ReplaceBy((IDocCommentNode)comment.GetTokenType().Create(expected));
      }

      /// <summary>Whether a parameter list follows an identifier that ends at <paramref name="end"/>, after its type parameters, as in <c>Pick{T}(T)</c>.</summary>
      bool ParameterListFollows(int end)
      {
         var at = AfterTypeParameters(end);
         return at < _original.Length && _original[at] == '(';
      }

      int AfterTypeParameters(int at)
      {
         if(at >= _original.Length || _original[at] != '{') return at;
         for(var depth = 0; at < _original.Length; at++)
         {
            if(_original[at] == '{') depth++;
            else if(_original[at] == '}' && --depth == 0) return at + 1;
         }
         return at;
      }
   }
}
