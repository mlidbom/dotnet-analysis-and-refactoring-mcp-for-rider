#nullable enable
using System;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Files;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Search;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   The calls the C# compiler makes to an interpolated string handler for each <c>$"…"</c> converted to it: the
///   handler's constructor, its <c>AppendLiteral</c> for the literal text and an <c>AppendFormatted</c> for each value.
///   ReSharper holds them as references of the interpolated string and of its values, though no code names them.
/// </summary>
/// <remarks>
///   ReSharper's finder reads only the files whose words include one the member is written as, such as
///   <c>AppendFormatted</c> or the handler type's name for its constructor, and a <c>$"…"</c> holds none of them: until
///   2026-12-11, <see cref="ReferenceSearch"/> found none of these calls, as Rider's Find Usages doesn't. So for a member
///   such a call can reach, the interpolated strings in every file that can see it are read too.
/// </remarks>
static class HandlerCallsInInterpolatedStrings
{
   /// <summary>
   ///   Whether the compiler can call <paramref name="element"/> for a <c>$"…"</c>: a constructor, an
   ///   <c>AppendLiteral</c> or an <c>AppendFormatted</c> of a type marked as an interpolated string handler.
   /// </summary>
   public static bool CanReach(IDeclaredElement element) =>
      element is IConstructor or IMethod { ShortName: "AppendLiteral" or "AppendFormatted" }
      && ((ITypeMember)element).ContainingType is {} handler
      && handler.HasAttributeInstance(PredefinedType.INTERPOLATED_STRING_HANDLER_ATTRIBUTE_FQN, inherit: false);

   /// <summary>
   ///   Hands <paramref name="consume"/> each reference of an interpolated string in <paramref name="files"/> that
   ///   resolves to <paramref name="element"/>, until it answers <see cref="FindExecution.Stop"/>.
   /// </summary>
   public static void Find(IDeclaredElement element, ISearchDomain files, Func<IReference, FindExecution> consume) =>
      files.Accept(new InterpolatedStringsVisitor(element, consume));

   /// <summary>
   ///   Reads the interpolated strings of each file, or part of a file, a search domain holds, for the references that
   ///   resolve to <paramref name="handlerMember"/>.
   /// </summary>
   sealed class InterpolatedStringsVisitor(IDeclaredElement handlerMember, Func<IReference, FindExecution> consume) : SearchDomainVisitor
   {
      bool _stopped;

      public override bool ProcessingIsFinished => _stopped;

      public override void VisitPsiSourceFile(IPsiSourceFile sourceFile)
      {
         if(sourceFile.GetDominantPsiFile<CSharpLanguage>() is {} file)
            VisitElement(file);
      }

      public override void VisitElement(ITreeNode element)
      {
         foreach(var interpolatedString in element.ThisAndDescendants<IInterpolatedStringExpression>())
         {
            ConsiderTheReferencesOf(interpolatedString);
            foreach(var value in interpolatedString.InsertsEnumerable)
               ConsiderTheReferencesOf(value);
            if(_stopped) return;
         }
      }

      void ConsiderTheReferencesOf(ITreeNode node)
      {
         foreach(var reference in node.GetReferences())
            if(!_stopped && handlerMember.Equals(reference.Resolve().DeclaredElement))
               _stopped = consume(reference) == FindExecution.Stop;
      }
   }
}
