#nullable enable
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.CSharp.Util;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   An element of a tuple in code with no name written for it, whose value is a reference, such as the first of
///   <c>(Freezing, Boiling)</c>: C# names it after the reference, <c>Freezing</c>, unless another element of the tuple
///   has that sname too. A conversion can also drop it, as when the tuples of an implicitly typed
///   array disagree. Check before renaming, while the original inferred type is still available.
/// </summary>
sealed class ImplicitlyNamedTupleElement
{
   readonly ITupleComponent _element;

   readonly IPsiSourceFile _file;

   readonly string _implicitName;

   ImplicitlyNamedTupleElement(ITupleComponent element, IPsiSourceFile file, string implicitName, bool cSharpNamesIt)
   {
      _element = element;
      _file = file;
      _implicitName = implicitName;
      CSharpNamesIt = cSharpNamesIt;
   }

   /// <summary>
   ///   The element whose value is the reference <paramref name="token"/>, of <paramref name="file"/>, is the name of, if
   ///   it has no name written and its implicit name is <paramref name="name"/>; null for any other token.
   /// </summary>
   public static ImplicitlyNamedTupleElement? NamedBy(ITreeNode token, IPsiSourceFile file, string name) =>
      token.Parent is IReferenceExpression reference
   && reference.NameIdentifier == token
   && TupleComponentNavigator.GetByValue(reference) is { NameIdentifier: null } element
   && element.GetInferredName() == name
   && TupleExpressionNavigator.GetByComponent(element) is {} tuple
         ? new ImplicitlyNamedTupleElement(element, file, name, KeepsInferredName(name, element, tuple))
         : null;

   /// <summary>
   ///   Whether the inferred sname survives both duplicate labels and conversion to the target tuple type.
   /// </summary>
   public bool CSharpNamesIt { get; }

   /// <summary>
   ///   Whether a rename has written out the element's implicit name, its old name, as ReSharper's rename does where the
   ///   tuple's type is inferred: the element now has it written, and its value is a reference with another name.
   /// </summary>
   public bool HasItsOldNameWrittenOut =>
      _element.IsValid()
   && _element.NameIdentifier?.Name == _implicitName
   && _element.Value is IReferenceExpression { NameIdentifier: {} renamed }
   && renamed.Name != _implicitName;

   /// <summary>Takes the name written for the element out again, with its colon: <c>(Frost, Frost)</c>, not <c>(Freezing: Frost, Freezing: Frost)</c>.</summary>
   public void TakeOutItsWrittenName() => _element.SetComponentName(null);

   /// <summary>Where the element is: the path of its file in the work tree, its line number, and the line.</summary>
   public string Place(SolutionRoot root)
   {
      var range = _element.GetDocumentRange();
      var (line, _) = PsiHelpers.GetLineColumn(range.StartOffset);
      return $"{root.Relative(_file.GetLocation().FullPath)}:{line}: {PsiHelpers.LineText(range.Document, line).Trim()}";
   }

   static bool KeepsInferredName(string name, ITupleComponent element, ITupleExpression tuple)
   {
      if(tuple.Components.Any(it => it != element && (it.NameIdentifier?.Name ?? it.GetInferredName()) == name)) return false;
      var target = tuple.GetTargetType();
      if(target.AsTupleType() is not {} converted) return !(target is IDeclaredType type && type.GetTypeElement().IsValueTuple());
      return converted.GetComponents().ElementAtOrDefault(tuple.Components.IndexOf(element)).ExplicitName == name;
   }
}
