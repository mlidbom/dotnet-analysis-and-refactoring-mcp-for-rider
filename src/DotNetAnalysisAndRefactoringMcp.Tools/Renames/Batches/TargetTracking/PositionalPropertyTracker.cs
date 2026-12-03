#nullable enable
using System.Linq;
using JetBrains.ReSharper.Feature.Services.Refactorings.Specific.Rename;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>
///   Finds a positional record's property, such as <c>Factor</c> in <c>record Scale(int Factor)</c>, again by the name
///   of the parameter that declares it: the parameter whose declaration's name is at the name's <see cref="RenameSite"/>
///   now, and the property of its name in its record.
/// </summary>
/// <remarks>
///   Such a property has no declaration of its own for a <see cref="DeclarationNameTracker"/> to track. ReSharper's
///   Rename starts from its parameter, which it calls the property's primeval element.
/// </remarks>
sealed class PositionalPropertyTracker : SiteTracker
{
   PositionalPropertyTracker(RenameSite parameterName) : base(parameterName) {}

   /// <summary>
   ///   A tracker of the name of the parameter that declares <paramref name="element"/>; null unless it is a property
   ///   declared by a parameter, whose main declaration has a name in a source file.
   /// </summary>
   public static PositionalPropertyTracker? Of(IDeclaredElement element) =>
      TheParameterDeclaring(element) is {} parameter && MainDeclaration.Of(parameter) is {} declaration && RenameSite.AtTheNameOf(declaration) is {} name
         ? new PositionalPropertyTracker(name)
         : null;

   public override IDeclaredElement? Current() =>
      Site.DeclarationNamedHere()?.DeclaredElement is IParameter parameter
         ? parameter.GetContainingType()?.Properties.SingleOrDefault(it => it.ShortName == parameter.ShortName)
         : null;

   /// <summary>The parameter that declares <paramref name="element"/>, if it is a property with no declaration of its own.</summary>
   static IParameter? TheParameterDeclaring(IDeclaredElement element) =>
      element is IProperty && MainDeclaration.Of(element) == null
         ? RenameRefactoringService.Instance.GetPrimevalDeclaredElement(element, null) as IParameter
         : null;
}
