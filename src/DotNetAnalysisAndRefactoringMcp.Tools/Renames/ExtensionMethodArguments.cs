#nullable enable
using System.Linq;
using JetBrains.ReSharper.Feature.Services.Occurrences;
using JetBrains.ReSharper.Feature.Services.Refactorings.Conflicts;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.DeclaredElements;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Search;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Refactorings.Rename;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>Named arguments refer to the generated static method's parameter.
/// Its declaration is shared with the source parameter, even when the receiver shifts its position.</summary>
static class ExtensionMethodArguments
{
   /// <summary>A rename requested at a named argument starts at its source parameter, just as a batch does.</summary>
   public static IDeclaredElement? SourceParameterOrSelf(IDeclaredElement? element) =>
      element is IParameter { ContainingParametersOwner: ICSharpExtensionSecondaryMember } parameter
         ? parameter.GetDeclarations().OfType<IParameterDeclaration>().FirstOrDefault()?.DeclaredElement ?? parameter
         : element;

   public static void Include(IDeclaredElement? element, ReferencesStore references)
   {
      if(element is not IParameter { ContainingParametersOwner: ICSharpExtensionMemberWithSecondaryMember method } parameter) return;
      var generated = method.SecondaryMember.Parameters.Single(it => SharesDeclaration(it, parameter));
      ReferenceSearch.Find(generated, result =>
      {
         if(result is FindResultReference found && found.Reference.GetTreeNode() is ICSharpArgument
         && generated.Equals(found.Reference.Resolve().DeclaredElement))
            references.SaveReference(parameter, found.Reference);
         return FindExecution.Continue;
      });
   }

   /// <summary>
   ///   Rider checks the updated reference against the source parameter. Only disregard that
   ///   conflict when the argument resolves to the same declaration through the generated method.
   /// </summary>
   public static bool BindsToRenamedParameter(IDeclaredElement? renamed, IConflict conflict)
   {
      if(renamed is not IParameter { ContainingParametersOwner: ICSharpExtensionMemberWithSecondaryMember method } parameter
      || conflict is not Conflict { Type: ConflictType.CANNOT_UPDATE_USAGE_CONFLICT } usage
      || usage.GetOccurrences(null).ToArray() is not [RangeOccurrence occurrence]) return false;

      using var context = CompilationContexts.For(occurrence.SourceFile);
      if(PsiHelpers.GetPsiFile(occurrence.SourceFile) is not {} file) return false;
      var range = occurrence.GetDocumentRange();
      var token = file.FindTokenAt(file.Translate(range.StartOffset));
      if(token?.Parent is not ICSharpArgument argument || argument.NameIdentifier != token
      || argument.GetDocumentRange() != range) return false;
      var resolution = argument.ParameterNameReference.Resolve();
      return resolution.ResolveErrorType == ResolveErrorType.OK
          && resolution.DeclaredElement is IParameter bound
          && Equals(bound.ContainingParametersOwner, method.SecondaryMember)
          && SharesDeclaration(bound, parameter);
   }

   static bool SharesDeclaration(IParameter generated, IParameter source) =>
      generated.GetDeclarations().Intersect(source.GetDeclarations()).Any();
}
