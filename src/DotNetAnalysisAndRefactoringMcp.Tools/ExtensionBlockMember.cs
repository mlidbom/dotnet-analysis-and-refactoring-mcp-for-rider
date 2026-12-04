#nullable enable
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.DeclaredElements;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   A member of a C# 14 extension block, which ReSharper's model holds in two forms: as the block declares it, and
///   as the static method it compiles to in the block's class, which ReSharper calls its secondary member. A method or
///   an operator compiles to one, a property to one for each accessor, such as <c>get_Diameter(circle:Circle)</c>.
/// </summary>
/// <remarks>
///   A call of a method written as C#, <c>link.ReadAPathOnWindowsAsWritten(markdown)</c>, refers to its compiled form,
///   so a search for the references to the declared form alone finds none of its calls. A read of a property refers
///   to the declared form. Until 2026-12-04, find_usages of Mavalonia's
///   <c>LinkInlineEX.ReadAPathOnWindowsAsWritten</c>, asked by its name or at its declaration, found no usages, though
///   <c>MarkdigParser</c> calls it, and asked at that call it found the call.
/// </remarks>
public static class ExtensionBlockMember
{
   /// <summary>
   ///   Every form of the member that <paramref name="element"/> is a form of, the declared one first, whose references
   ///   are all references to it; <paramref name="element"/> alone when it is no extension block's member.
   /// </summary>
   public static IReadOnlyList<IDeclaredElement> FormsOf(IDeclaredElement element)
   {
      var declared = AsDeclared(element);
      return declared is ITypeMember { ContainingType: ITypeExtension } ? [declared, .. CompiledFormsOf(declared)] : [element];
   }

   /// <summary>
   ///   The member as its block declares it, for <paramref name="element"/> in its compiled form: a property, for one of
   ///   its accessors' compiled forms. <paramref name="element"/> itself otherwise.
   /// </summary>
   public static IDeclaredElement AsDeclared(IDeclaredElement element) =>
      element is ICSharpExtensionSecondaryMember compiled
         ? compiled.DeclaringMember is IAccessor accessor ? accessor.OwnerMember : compiled.DeclaringMember
         : element;

   static IEnumerable<IDeclaredElement> CompiledFormsOf(IDeclaredElement declared) => declared switch
   {
      ICSharpExtensionMemberWithSecondaryMember member => [member.SecondaryMember],
      IProperty property                               => new IDeclaredElement?[] { property.Getter, property.Setter }
                                                            .OfType<ICSharpExtensionMemberWithSecondaryMember>()
                                                            .Select(it => it.SecondaryMember),
      _                                                => []
   };
}
