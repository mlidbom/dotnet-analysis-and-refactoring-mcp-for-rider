#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   The <see cref="ImplicitlyNamedTupleElement"/>s whose implicit name is the old name of what a rename renames, found
///   before it runs, and what it made of them: ReSharper's rename writes such an element's old name out,
///   <c>Same((Freezing: Frost, Boiling))</c>, where the tuple's type is inferred, as a generic method's type argument or
///   a <c>var</c>'s type is, so that code that reads the element by that name still compiles.
/// </summary>
/// <remarks>
///   <para>
///     It writes the name out also where C# names no element by it, since two elements have it: the elements then have
///     the same name written, which doesn't compile (CS8127), or a name they didn't have. On 2026-12-11 a batch of
///     renames in MachineStalls wrote <c>(ToolingsTestCopies: AgentSession.CloytsTestCopies, ToolingsTestCopies:
///     AgentSession.CloytsTestCopies)</c> in three places, which its build found and Royder didn't. So those names are
///     taken out again, inside the rename's transaction, and those C# did name the element by are lines of the answer.
///   </para>
///   <para>
///     Found in the files with the old name in them, as ReSharper's word index finds them, which its search for usages
///     reads too: a file's tree is built only if its text has the old name where it can end a tuple element.
///   </para>
/// </remarks>
sealed class ImplicitlyNamedTupleElements
{
   readonly IReadOnlyList<ImplicitlyNamedTupleElement> _elements;

   readonly SolutionRoot _root;

   readonly SkippedElements _skipped;

   readonly List<string> _keptPlaces = [];

   ImplicitlyNamedTupleElements(IReadOnlyList<ImplicitlyNamedTupleElement> elements, SolutionRoot root, SkippedElements skipped)
   {
      _elements = elements;
      _root = root;
      _skipped = skipped;
   }

   /// <summary>Those in <paramref name="solution"/>'s C# files before a rename of what is named <paramref name="oldName"/>.</summary>
   public static ImplicitlyNamedTupleElements Before(ISolution solution, string oldName)
   {
      var skipped = new SkippedElements();
      List<ImplicitlyNamedTupleElement> elements = [];
      foreach(var sourceFile in solution.GetPsiServices().WordIndex.GetFilesContainingAllSubwords(oldName).Where(it => it.IsValid()))
         skipped.Guard(() => sourceFile.GetLocation().Name, () => elements.AddRange(In(sourceFile, oldName)));
      return new(elements, SolutionRoot.Of(solution), skipped);
   }

   /// <summary>
   ///   After the rename, in its transaction: takes out the names it wrote out for elements C# named by none, and keeps
   ///   the places of those it wrote out for elements C# did name by it, for <see cref="Lines"/>.
   /// </summary>
   public void TakeOutTheNamesCSharpDidntGive()
   {
      var writtenOut = _elements.Where(it => it.HasItsOldNameWrittenOut).ToList();
      foreach(var element in writtenOut.Where(it => !it.CSharpNamesIt))
         element.TakeOutItsWrittenName();
      _keptPlaces.AddRange(writtenOut.Where(it => it.CSharpNamesIt).Select(it => it.Place(_root)).Distinct());
   }

   /// <summary>
   ///   The answer's lines for the names the rename wrote out and kept, each by its place, read in its transaction, as a
   ///   preview's rollback undoes them; none when it kept none.
   /// </summary>
   public IEnumerable<string> Lines()
   {
      if(_keptPlaces.Count > 0)
      {
         yield return $"Rider's Rename writes the old name out for {_keptPlaces.Count} tuple {(_keptPlaces.Count == 1 ? "element" : "elements")} "
                    + "that C# names by it, where the tuple's type is inferred, as a generic method's type argument is, so that "
                    + "code that reads the element by that name still compiles. Take the old name out where none does:";
         foreach(var place in _keptPlaces) yield return "  " + place;
      }
      if(_skipped.Line is {} skippedLine) yield return "Checking the tuple elements named by the old name, " + skippedLine;
   }

   /// <summary>
   ///   Those in <paramref name="sourceFile"/>, if it is C#, where its text has <paramref name="oldName"/> as it can end a
   ///   tuple element. Its tree is built only when its text has such a place.
   /// </summary>
   static IEnumerable<ImplicitlyNamedTupleElement> In(IPsiSourceFile sourceFile, string oldName)
   {
      var document = sourceFile.Document;
      List<int> places = [.. PlacesThatCanEndATupleElement(document.GetText(), oldName)];
      if(places.Count == 0 || PsiHelpers.GetPsiFile(sourceFile) is not ICSharpFile psiFile) yield break;
      foreach(var place in places)
         if(psiFile.FindTokenAt(psiFile.Translate(new DocumentOffset(document, place))) is {} token
         && ImplicitlyNamedTupleElement.NamedBy(token, sourceFile, oldName) is {} element)
            yield return element;
   }

   /// <summary>
   ///   Where <paramref name="text"/> has <paramref name="name"/> as a whole word followed, after any white space, by a
   ///   comma or a closing parenthesis, as a tuple element whose value is a reference with that name ends.
   /// </summary>
   static IEnumerable<int> PlacesThatCanEndATupleElement(string text, string name)
   {
      for(var index = text.IndexOf(name, StringComparison.Ordinal); index >= 0; index = text.IndexOf(name, index + name.Length, StringComparison.Ordinal))
         if((index == 0 || !IsPartOfAName(text[index - 1])) && TheElementCanEndAt(index + name.Length))
            yield return index;

      bool TheElementCanEndAt(int end)
      {
         while(end < text.Length && char.IsWhiteSpace(text[end])) end++;
         return end < text.Length && text[end] is ',' or ')';
      }
   }

   static bool IsPartOfAName(char character) => char.IsLetterOrDigit(character) || character == '_';
}
