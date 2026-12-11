#nullable enable
using System;
using System.Collections.Generic;
using JetBrains.Application.Progress;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Search;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>
///   ReSharper's search for the references to a declared element in the solution's code, over the files that can
///   hold one: those of the sprojs that can see the element, as Rider's own Find Usages searches.
/// </summary>
/// <remarks>
///   ReSharper's finder narrows the files it reads twice: by its word index, to the files holding a word the element
///   is written as, and to the element's own search domain (<see cref="DeclaredElementSearchExtensions.GetSearchDomain"/>),
///   the files of the sprojs that can see it. An indexer is written as no word, nor is an operator, and for such an
///   element the finder skips both narrowings and reads every file it is given. Given the whole solution, it took 22
///   to 35 s for an indexer in the fixture solution with Compze's 2,100 files, of which 52 can refer to it.<br/>
///   Rider's Find Usages (<c>SearchDeclaredElementUsagesRequest</c>) gives the finder the element's own search
///   domain, within the solution's, and so does this: the same domain the finder narrows to itself for an element
///   written as a word, so for such an element nothing changes.
/// </remarks>
public static class ReferenceSearch
{
   /// <summary>
   ///   Hands <paramref name="consume"/> each reference to <paramref name="element"/> that ReSharper finds in the
   ///   solution's code, until it answers <see cref="FindExecution.Stop"/>: for a C# 14 extension block's member,
   ///   the references to each of its <see cref="ExtensionBlockMember.FormsOf">forms</see>, and for a member of an
   ///   interpolated string handler, its <see cref="HandlerCallsInInterpolatedStrings">calls in interpolated strings</see>
   ///   too.
   /// </summary>
   public static void Find(IDeclaredElement element, Func<FindResult, FindExecution> consume)
   {
      var stopped = false;
      var found = new HashSet<IReference>();
      var consumer = new FindResultConsumer(result =>
      {
         if(result is FindResultReference reference) found.Add(reference.Reference);
         var execution = consume(result);
         stopped = execution == FindExecution.Stop;
         return execution;
      });
      foreach(var form in ExtensionBlockMember.FormsOf(element))
      {
         if(stopped) return;
         using var progress = NullProgressIndicator.Create();
         //performance: an indexer or operator of a type that many sprojs can see still leaves many files to read. The
         //   indexer of Compze's IReadOnlyEntityCollection, with 1,866 such files, took 11.8 s, and EntityId's ==, with 2,845,
         //   6.4 s, in the fixture solution (2026-12-03). ReSharper's ParallelFinder, which Rider's Find Usages runs, took
         //   2.2 s for the first; it calls the consumer on several threads at once, which would have to be serialized.
         form.GetPsiServices().SingleThreadedFinder.FindReferences(form, FilesThatCanReferTo(form), consumer, progress);
      }

      if(!stopped && HandlerCallsInInterpolatedStrings.CanReach(element))
         HandlerCallsInInterpolatedStrings.Find(element,
                                                FilesThatCanReferTo(element),
                                                reference => found.Contains(reference) ? FindExecution.Continue : consume(new FindResultReference(reference, element)));
   }

   /// <summary>
   ///   The solution's files that can hold a reference to <paramref name="element"/>: its own search domain, within the
   ///   solution's sources, so that a compiled element is searched for in the solution alone, as before.
   /// </summary>
   static ISearchDomain FilesThatCanReferTo(IDeclaredElement element) =>
      element.GetSearchDomain().Intersect(SearchDomainFactory.Instance.CreateSearchDomain(element.GetSolution(), false));
}
