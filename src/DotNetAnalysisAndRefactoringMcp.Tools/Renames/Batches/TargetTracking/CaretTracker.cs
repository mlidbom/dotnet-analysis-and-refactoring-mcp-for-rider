#nullable enable
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Tree;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>
///   Finds a target again by the caret the caller gave, its batch item's <c>filePath</c>, <c>line</c> and
///   <c>column</c>: the symbol at the caret's <see cref="RenameSite"/> now, if it is of the target's kind.
/// </summary>
/// <remarks>
///   For a target with no declaration to track, such as a named tuple element, whose rename starts from the caret
///   (<see cref="HeadlessTupleElementRename"/>). So <see cref="Current"/> also moves the item's caret to where the
///   site is now.
/// </remarks>
sealed class CaretTracker : SiteTracker
{
   readonly DeclaredElementType _kind;
   readonly JObject _item;

   CaretTracker(RenameSite caret, DeclaredElementType kind, JObject item) : base(caret)
   {
      _kind = kind;
      _item = item;
   }

   /// <summary>
   ///   A tracker of the caret <paramref name="item"/> gives for <paramref name="element"/>; null when it gives none, or
   ///   one at no node of a source file.
   /// </summary>
   public static CaretTracker? Of(ISolution solution, IDeclaredElement element, JObject item)
   {
      if(item["filePath"]?.ToString() is not {} path || PsiHelpers.GetSourceFile(solution, path) is not {} source) return null;
      var (offset, error) = DocumentPositions.OffsetOf(source.Document, item.Value<int>("line"), item.Value<int>("column"));
      return error == null && PsiHelpers.NodeAt(source, offset) is {} node
                ? new CaretTracker(new RenameSite(source, node.GetDocumentRange(), element is INamedTupleComponent), element.GetElementType(), item)
                : null;
   }

   public override IDeclaredElement? Current()
   {
      if(Site.Current is not {} range) return null;
      MoveTheCaret(range);
      var source = Site.Source;
      using var context = CompilationContexts.For(source);
      var node = PsiHelpers.NodeAt(source, range.TextRange.StartOffset);
      return node != null && PsiHelpers.GetDeclaredElement(node) is {} named && named.GetElementType() == _kind ? named : null;
   }

   void MoveTheCaret(DocumentRange range)
   {
      var (line, column) = PsiHelpers.GetLineColumn(range.StartOffset);
      _item["line"] = line;
      _item["column"] = column;
   }
}
