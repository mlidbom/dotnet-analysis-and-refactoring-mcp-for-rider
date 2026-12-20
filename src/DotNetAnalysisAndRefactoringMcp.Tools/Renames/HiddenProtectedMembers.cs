#nullable enable
using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.DocumentModel;
using JetBrains.ReSharper.Feature.Services.Refactorings.Conflicts;
using JetBrains.ReSharper.Feature.Services.Refactorings.Conflicts.NavigationPoints;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.CSharp.Util;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Resources.Shell;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   Rider warns when a rename hides an inherited member. For protected members its attempt
///   to keep references bound can itself be illegal. Check the two declarations in the conflict
///   and the bindings of the casts in the edited files before committing.
/// </summary>
sealed class HiddenProtectedMembers
{
   readonly HashSet<ITypeMember> _hidden = [];

   public bool Any => _hidden.Count > 0;

   public string? ConflictIn(IConflict conflict)
   {
      if(conflict is not Conflict { Type: ConflictType.HIERARCHY_CONFLICT } hierarchy) return null;
      var members = hierarchy.GetOccurrences(null).OfType<IConflictOccurrence>().Select(it => it.TryGetDeclaredElement()).ToArray();
      if(members is not [ITypeMember inherited, ITypeMember renamed]
      || inherited.GetAccessRights() is not (AccessRights.PROTECTED or AccessRights.PROTECTED_AND_INTERNAL or AccessRights.PROTECTED_OR_INTERNAL)
      || !renamed.GetHiddenMembers().Any(it => Equals(it.Element, inherited))) return null;

      _hidden.Add(inherited);
      return $"error conflict: {PsiHelpers.GetQualifiedName(renamed)} hides protected member {PsiHelpers.GetQualifiedName(inherited)}";
   }

   public string? CorrectCasts(EditTransaction transaction)
   {
      if(!Any) return null;
      var changes = transaction.RollbackChanges;
      using var writing = WriteLockCookie.Create();
      foreach(var file in transaction.ChangedFiles)
      {
         using var context = CompilationContexts.For(file);
         if(PsiHelpers.GetPsiFile(file) is not ICSharpFile tree) continue;
         List<IReferenceExpression> references = [];
         foreach(var reference in tree.Descendants().OfType<IReferenceExpression>())
            if(reference.QualifierExpression?.GetOperandThroughParenthesis() is ICastExpression cast
            && WrittenByThisRename(cast, changes[file.Document]))
               references.Add(reference);

         foreach(var reference in references)
         {
            if(reference.Reference.Resolve().DeclaredElement is not ITypeMember member || !_hidden.Contains(member)) continue;
            if(!TryQualifyingWithBase(reference, member))
               return $"Cannot safely qualify {PsiHelpers.GetQualifiedName(member)} with 'base' in {file.GetLocation().Name}.";
         }
      }
      return null;
   }

   /// <summary>Follow the opening parenthesis backwards. Leave casts already in the file alone.</summary>
   static bool WrittenByThisRename(ICastExpression cast, List<DocumentChange> changes)
   {
      var offset = cast.GetDocumentRange().TextRange.StartOffset;
      foreach(var undo in changes)
      {
         if(offset < undo.StartOffset) continue;
         if(offset < undo.StartOffset + undo.OldLength) return true;
         offset += undo.NewText.Length - undo.OldLength;
      }
      return false;
   }

   /// <summary>Calling through <c>base</c> bypasses virtual dispatch. Preserve the receiver and dispatch as well as the declaration.</summary>
   static bool TryQualifyingWithBase(IReferenceExpression reference, ITypeMember member)
   {
      if(reference.QualifierExpression?.GetOperandThroughParenthesis() is not ICastExpression { Op: IThisExpression }) return false;
      if(member is IModifiersOwner { IsAbstract: true } or { IsVirtual: true } or { IsOverride: true }) return false;

      reference.SetQualifierExpression(CSharpElementFactory.GetInstance(reference).CreateExpression("base"));
      var resolution = reference.Reference.Resolve();
      return resolution.ResolveErrorType == ResolveErrorType.OK && Equals(resolution.DeclaredElement, member);
   }
}
