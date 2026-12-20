using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Application;
using JetBrains.Metadata.Reader.Impl;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Resolve;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;
using JetBrains.Util;

namespace DotNetAnalysisAndRefactoringMcp.FileErrors;

/// <summary>Syntax, resolve and access errors shared by edits and <c>get_file_errors</c>.</summary>
static class SourceErrors
{
   /// <summary>Members bound by compiler patterns that a source generator may supply.</summary>
   static readonly HashSet<string> PatternMembers = new HashSet<string>
                                                    {
                                                       "Deconstruct",
                                                       "GetEnumerator",
                                                       "GetAsyncEnumerator",
                                                       "MoveNext",
                                                       "Current",
                                                       "GetAwaiter",
                                                       "GetResult",
                                                       "Dispose",
                                                       "Add",
                                                       "Slice",
                                                    };

   public static FileReport Inspect(IPsiSourceFile sourceFile, Func<bool> stop = null)
   {
      var psiFile = PsiHelpers.GetPsiFile(sourceFile);
      if(psiFile == null)
         return FileReport.Failure("Could not get PSI tree for file");

      // Analysis below may reach ReSharper code that reads the ambient compilation context.
      using var context = CompilationContexts.For(sourceFile);
      var unloaded = UnloadedProject(sourceFile);
      if(unloaded != null)
         return FileReport.Failure(unloaded);

      var report = new FileReport();
      foreach(var node in psiFile.Descendants())
      {
         if(stop?.Invoke() == true) break;
         try
         {
            Inspect(node, report);
         }
         catch(Exception exception) when(exception is not OperationCanceledException)
         {
            // ReSharper can throw from deep inside its own analysis (observed: injected-PSI
            // collection over a stale chameleon). One bad node must not lose the whole file.
            Interruption.Current.CheckAndThrow();
            report.InspectionFailed(exception);
         }
      }

      return report;
   }

   /// <summary>
   /// A project whose references are not loaded or restored resolves nothing, and listing every unresolved
   /// name in it buries the one useful fact (observed: 81k characters for one file).
   /// </summary>
   static string UnloadedProject(IPsiSourceFile sourceFile)
   {
      var module = sourceFile.PsiModule;
      var objectType = module.GetPredefinedType().Object.GetTypeElement();
      var listType = TypeElementUtil.GetTypeElementByClrName(new ClrTypeName("System.Collections.Generic.List`1"), module);
      if(objectType != null && listType != null)
         return null;

      var project = sourceFile.GetProject()?.Name ?? module.DisplayName;

      return $"Project {project} is not loaded or restored in Rider (System.Object or List<T> does not resolve), "
           + "so diagnostics are unavailable. Reload or restore the project in Rider, or use dotnet build.";
   }

   static void Inspect(ITreeNode node, FileReport report)
   {
      // Syntax errors.
      if(node is IErrorElement errorElement)
         report.Add(node, "error", errorElement.ErrorDescription);

      // A reference inside a string literal is an injected language (regex, HTML, ...), never a
      // compile error, and asking for it triggers ReSharper's injected-PSI scan of the whole file.
      if(PsiHelpers.IsLiteral(node))
         return;

      // Unresolved references. A '_' is a discard (`out _`, `(_, x)`), never a name to resolve.
      foreach(var reference in node.GetReferences())
      {
         if(reference.GetName() == "_")
            continue;

         var resolution = reference.Resolve();
         var errorType = resolution.ResolveErrorType;
         if(IsNoFailure(errorType))
            continue;

         var name = reference.GetName();
         if(IsInADocComment(node))
         {
            var ambiguous = reference is IDocCRefElement { LPar: null } && resolution.Result.Candidates.Count > 1;
            report.AddUnresolvedInADocComment(reference, name, ambiguous);
            continue;
         }

         if(errorType == ResolveErrorType.ACCESS_RIGHTS)
         {
            report.AddInaccessible(node, name, MissingFriendGrant.For(resolution, node.GetPsiModule()));
            continue;
         }

         var severity = errorType == ResolveErrorType.DYNAMIC ? "warning" : "error";
         var unverified = MayBeGenerated(node, name) ? " (unverified: may be source-generated)" : "";
         report.AddUnresolved(node, severity, $"Cannot resolve symbol '{name}'{unverified}");
      }
   }

   static bool IsInADocComment(ITreeNode node) => node is IDocCommentBlock || node.GetContainingNode<IDocCommentBlock>() != null;

   /// <summary>
   ///   Whether a reference that didn't resolve to an element failed nonetheless: not when resolving it is pointless, nor
   ///   when it deconstructs a tuple, which has no <c>Deconstruct</c> method to resolve to, since the compiler
   ///   deconstructs it itself. Until 2026-11-15 each such deconstruction was reported as an unresolved 'Deconstruct'.
   /// </summary>
   static bool IsNoFailure(ResolveErrorType errorType) =>
      errorType == ResolveErrorType.OK
   || errorType == ResolveErrorType.IGNORABLE
   || errorType == CSharpResolveErrorType.VALUETUPLE_DECONSTRUCTION
   || errorType == CSharpResolveErrorType.ITUPLE_DECONSTRUCTION;

   /// <summary>
   /// Whether an unresolved name could be a member a source generator adds: a pattern member, or a member of
   /// a partial type (the qualifier's, or the enclosing one for an unqualified name).
   /// </summary>
   static bool MayBeGenerated(ITreeNode node, string name)
   {
      if(PatternMembers.Contains(name))
         return true;

      if(node is IReferenceExpression { QualifierExpression: {} qualifier })
         return IsPartial(qualifier.Type().GetTypeElement());

      return node is IReferenceExpression && IsPartial(node.GetContainingNode<IClassLikeDeclaration>()?.DeclaredElement);
   }

   static bool IsPartial(ITypeElement type) =>
      type != null && type.GetDeclarations().OfType<IClassLikeDeclaration>().Any(x => x.IsPartial);
}
