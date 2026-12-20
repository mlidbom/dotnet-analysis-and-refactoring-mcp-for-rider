#nullable enable
using System;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.CSharp.Util;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;
using JetBrains.ReSharper.Refactorings.CSharp.ChangeType;
using JetBrains.ReSharper.Refactorings.RenameTupleComponent;
using JetBrains.ReSharper.Resources.Shell;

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
   bool CSharpNamesIt { get; }

   /// <summary>
   ///   Whether a rename has written out the element's implicit name, its old name, as ReSharper's rename does where the
   ///   tuple's type is inferred: the element now has it written, and its value is a reference with another name.
   /// </summary>
   public bool HasItsOldNameWrittenOut =>
      _element.IsValid()
   && _element.NameIdentifier?.Name == _implicitName
   && _element.Value is IReferenceExpression { NameIdentifier: {} renamed }
   && renamed.Name != _implicitName;

   /// <summary>
   ///   Remove the label that Rider added. Keep it only if a reader loses its binding without it.
   ///   Even two locals in one method with identical tuple types can need different labels.
   /// </summary>
   public bool KeepOnlyIfRead()
   {
      using var context = CompilationContexts.For(_file);
      var readers = CSharpNamesIt ? Readers() : [];
      using var writing = WriteLockCookie.Create();
      _element.SetComponentName(null);
      if(readers.All(StillReadsTheElement)) return false;
      _element.SetComponentName(_implicitName);
      return true;
   }

   IReference[] Readers()
   {
      var scope = CSharpChangeScopeHelper.GetContainingMemberDeclarationOrTopLevelCodeOrFile(_element)
               ?? throw new InvalidOperationException("The inferred tuple label has no source scope.");
      return [.. NamedTupleComponentSearcher.GetInstance(_element.Language).FindReferencesInScope(_implicitName, scope)
                                           .Where(it => it.GetTreeNode() is not (ITupleComponent or ITupleTypeComponent))];
   }

   bool StillReadsTheElement(IReference reader) =>
      reader.IsValid() && reader.Resolve().DeclaredElement is INamedTupleComponent component && component.ShortName == _implicitName;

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
