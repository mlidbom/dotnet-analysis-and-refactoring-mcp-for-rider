#nullable enable
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   The declaration of a symbol that a tool shows when it shows one: for a type declared in parts, the part in the file
///   named after it, such as <c>IThreadGate.cs</c> rather than <c>IThreadGate.Implementation.cs</c>.
/// </summary>
/// <remarks>
///   ReSharper lists a symbol's declarations in no order a reader would choose: the part in <c>Palette.Mixing.cs</c>
///   before the one in <c>Palette.cs</c>. The symbol linker's session saw it list the part edited last first: a freshly
///   indexed solution gave <c>Palette.cs</c>, and after an edit of <c>Palette.Mixing.cs</c> that part. On 2026-11-24 get_symbol_source for Compze's <c>IThreadGate</c> returned the
///   220 lines of its private implementation's part, and the agent read <c>IThreadGate.cs</c> after it.
/// </remarks>
static class MainDeclaration
{
   /// <summary>The declaration to show, or nothing for a symbol without one, such as a compiled one.</summary>
   public static IDeclaration? Of(IDeclaredElement element) => InOrder(element).FirstOrDefault();

   /// <summary>
   ///   <paramref name="element"/>'s declarations: the one in the file named after it first, then those in the other
   ///   files of the solution, then those in a <see cref="GeneratedFile"/>, each in ReSharper's order.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-11 a nested type, whose file is named after its containing type too, such as
   ///   <c>AigentInItsRow.StateInItsRow.cs</c>, had no part in a file named after it, and its main declaration was
   ///   whichever ReSharper listed first: at times the part MemoryPack's source generator wrote. A batch of renames found
   ///   no such type again in that file, which has no path, and renamed none of seven.
   /// </remarks>
   public static IList<IDeclaration> InOrder(IDeclaredElement element)
   {
      var namedAfter = FileNamesOf(element);
      return [..element.GetDeclarations().OrderBy(it => Rank(it, namedAfter))];
   }

   /// <summary>Where <paramref name="declaration"/> comes in <see cref="InOrder"/>: lower first.</summary>
   static int Rank(IDeclaration declaration, IReadOnlyCollection<string> namedAfter) =>
      declaration.GetSourceFile() is not {} file || GeneratedFile.Of(file) != null ? 2
    : namedAfter.Contains(file.GetLocation().NameWithoutExtension) ? 0
    : 1;

   /// <summary>
   ///   The names, without extension, of the file named after <paramref name="element"/>: its own, and for a nested
   ///   type its containing types' and its own joined by dots, such as <c>Swatch.Tint</c>.
   /// </summary>
   static IReadOnlyCollection<string> FileNamesOf(IDeclaredElement element)
   {
      if(element is not ITypeElement { } type || type.GetContainingType() == null) return [element.ShortName];

      var names = new List<string>();
      for(var containing = type; containing != null; containing = containing.GetContainingType())
         names.Insert(0, containing.ShortName);
      return [element.ShortName, string.Join(".", names)];
   }
}
