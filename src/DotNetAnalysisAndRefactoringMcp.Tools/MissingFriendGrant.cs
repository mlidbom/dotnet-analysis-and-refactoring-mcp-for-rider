#nullable enable
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Resolve;
using JetBrains.ReSharper.Psi.Modules;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   A caller that Rider cannot see as a friend may be one in the build. Identify what Rider
///   resolved so the caller can check the grant before acting on a cascade of errors.
/// </summary>
static class MissingFriendGrant
{
   internal static string? At(IPsiSourceFile file, int offset)
   {
      using var context = CompilationContexts.For(file);
      var token = PsiHelpers.NodeAt(file, offset);
      if(token?.GetContainingNode<IReferenceExpression>() is not {} reference || reference.NameIdentifier != token) return null;
      return For(reference.Reference.Resolve(), file.PsiModule);
   }

   internal static string? For(ResolveResultWithInfo resolution, IPsiModule caller)
   {
      if(resolution.ResolveErrorType != ResolveErrorType.ACCESS_RIGHTS || resolution.DeclaredElement is not ITypeMember member) return null;
      if(member.GetAccessRights() is not (AccessRights.INTERNAL or AccessRights.PROTECTED_AND_INTERNAL)) return null;
      if(member.Module.AreInternalsVisibleTo(caller)) return null;

      var from = member.Module is IAssemblyPsiModule compiled ? compiled.Assembly.Location.ShortPresentation : member.Module.DisplayName;
      return $"note: Rider sees no InternalsVisibleTo from {from} to {caller.DisplayName}. " +
             "The build may use a different reference or grant. Run dotnet build before fixing access errors or related errors.";
   }
}
