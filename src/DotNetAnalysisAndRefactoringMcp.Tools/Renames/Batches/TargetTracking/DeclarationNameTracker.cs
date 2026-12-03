#nullable enable
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>
///   Finds a target again by the name in its declaration: the declaration whose name is at the name's
///   <see cref="RenameSite"/> now, if it declares a symbol of the target's kind.
/// </summary>
sealed class DeclarationNameTracker : SiteTracker
{
   readonly DeclaredElementType _kind;

   DeclarationNameTracker(RenameSite name, DeclaredElementType kind) : base(name) => _kind = kind;

   /// <summary>A tracker of the name in <paramref name="element"/>'s main declaration; null when it has none with a name in a source file.</summary>
   public static DeclarationNameTracker? Of(IDeclaredElement element) =>
      MainDeclaration.Of(element) is {} declaration && RenameSite.AtTheNameOf(declaration) is {} name
         ? new DeclarationNameTracker(name, element.GetElementType())
         : null;

   public override IDeclaredElement? Current() =>
      Site.DeclarationNamedHere()?.DeclaredElement is {} element && element.GetElementType() == _kind ? element : null;
}
