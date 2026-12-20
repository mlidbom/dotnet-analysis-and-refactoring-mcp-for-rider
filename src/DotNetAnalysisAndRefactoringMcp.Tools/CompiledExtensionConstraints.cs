#nullable enable
using System;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Resolve;
using JetBrains.ReSharper.Psi.Impl.reflection2.elements.Compiled;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   C# binds an extension call to the declaration in the extension block. ReSharper can instead
///   check the generated static method, whose type parameter can have a stricter nullability.
///   Calling that static method directly really does require the stricter constraint.
/// </summary>
static class CompiledExtensionConstraints
{
   internal static bool OnlyTheStaticMethodRequiresNotNull(IPsiSourceFile file, int offset, string message)
   {
      using var context = CompilationContexts.For(file);
      var token = PsiHelpers.NodeAt(file, offset);
      if(token?.GetContainingNode<IReferenceExpression>() is not {} call || !IsMethodOrTypeArgument(token, call)) return false;
      if(call.Reference.Resolve().Result is not IExtensionMemberResolveResult { DeclaredElement: IMethod method }) return false;

      // The diagnostic identifies the parameter in its message. Keep the warning if we can't match it.
      var parameter = method.TypeParameters.FirstOrDefault(it => it.IsNotNullableValueOrReferenceType
                                                             && message.EndsWith($"'{it.ShortName}'", StringComparison.Ordinal));
      if(parameter == null || method.ContainingType == null) return false;

      foreach(var block in method.ContainingType.NestedTypes.OfType<ICompiledTypeExtension>())
         if(block.FindDeclaringTypeMember(method) is IMethod declaration)
            return declaration.TypeParameters.Any(it => it.ShortName == parameter.ShortName
                                                     && it.Nullability == TypeParameterNullability.NullableValueOrReferenceType);

      return false;
   }

   /// <summary>
   ///   The warning points at the method for an inferred argument, at the type for an explicit one.
   ///   An argument of a nested generic type has its own constraints.
   /// </summary>
   static bool IsMethodOrTypeArgument(ITreeNode token, IReferenceExpression call) =>
      token == call.NameIdentifier
   || (call.TypeArgumentList != null && token.GetContainingNode<ITypeArgumentList>() == call.TypeArgumentList);
}
