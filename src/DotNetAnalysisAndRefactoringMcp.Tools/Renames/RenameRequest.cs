#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   What a <c>rename_symbol</c> call asks for: a rename of a symbol to a new name, applied or only previewed, and
///   whether despite error conflicts.
/// </summary>
/// <remarks>
///   The symbol's names are read as the call starts: the rename may leave the element renamed, or no longer valid,
///   before the answer names it.
/// </remarks>
sealed class RenameRequest
{
   /// <summary>
   ///   In <c>new { file.Name }</c> the last identifier both reads a member and declares the projected
   ///   property. A rename here targets the property. Navigation still follows the expression.
   /// </summary>
   public static IDeclaredElement? TargetAt(ITreeNode token)
   {
      if(token.GetContainingNode<IAnonymousMemberDeclaration>() is { IsProjectionInitializer: true } projection
      && projection.GetNameTextRange().Contains(token.GetTreeStartOffset()))
         return projection.ReferenceToProperty.Resolve().DeclaredElement;
      return ExtensionMethodArguments.SourceParameterOrSelf(PsiHelpers.GetDeclaredElement(token));
   }

   /// <summary>A rename of <paramref name="named"/>, the symbol as the call names it, to <paramref name="newName"/>.</summary>
   public RenameRequest(IDeclaredElement named, string newName, bool isADryRun, bool appliesDespiteConflicts, bool renameParameterInHierarchy)
   {
      OldName = named.ShortName;
      Symbol = named switch
      {
         INamedTupleComponent tuple => $"tuple element {OldName} of {tuple.ContainingType.GetPresentableName(CSharpLanguage.Instance!)}",
         IAnonymousTypeProperty => $"anonymous type property {OldName}",
         IParameter { ContainingParametersOwner: IOverridableMember member } => $"parameter {PsiHelpers.GetQualifiedName(member)}.{OldName}",
         _ => $"{Signature.KindOf(named)} {PsiHelpers.GetQualifiedName(named)}"
      };
      NewName = newName;
      IsADryRun = isADryRun;
      AppliesDespiteConflicts = appliesDespiteConflicts;
      if(renameParameterInHierarchy && !KeepsTheName)
         Hierarchy = ParameterHierarchy.Of(named, newName);
      OldNames = Hierarchy == null ? [OldName] : [.. Hierarchy.AdditionalParameters.Select(it => it.ShortName).Prepend(OldName).Distinct()];
   }

   /// <summary>The parameters to include with the selected one, when the caller wants the whole hierarchy.</summary>
   public ParameterHierarchy? Hierarchy { get; }

   /// <summary>The symbol's name before the rename: <c>Area</c>.</summary>
   public string OldName { get; }

   /// <summary>Every spelling to check for implicit tuple elements and unresolved references, captured before editing.</summary>
   public IReadOnlyList<string> OldNames { get; }

   /// <summary>The symbol by its kind and qualified name, as the answers name it: <c>method Shapes.IShape.Area</c>.</summary>
   public string Symbol { get; }

   public string NewName { get; }

   /// <summary>
   ///   Whether the call only previews the rename, <c>dryRun</c>: what it changes is rolled back, and it renames no file.
   /// </summary>
   public bool IsADryRun { get; }

   /// <summary>
   ///   Whether the rename is applied even when ReSharper reports an error conflict, <c>applyDespiteConflicts</c>, which
   ///   leaves the usages it couldn't update correctly to fix by hand.
   /// </summary>
   public bool AppliesDespiteConflicts { get; }

   /// <summary>Whether <see cref="NewName"/> is the name the symbol has already.</summary>
   public bool KeepsTheName => string.Equals(OldName, NewName, StringComparison.Ordinal);

   /// <summary>
   ///   <see cref="Symbol"/> to <see cref="NewName"/>, as the answers' first lines say it:
   ///   <c>method Shapes.IShape.Area to Surface</c>.
   /// </summary>
   public override string ToString() => $"{Symbol} to {NewName}";
}
