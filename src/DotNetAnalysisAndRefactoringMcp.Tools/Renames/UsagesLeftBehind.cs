#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   References in code with the old sname that Rider cannot resolve. These may belong to the renamed
///   symbol or to another symbol with the same sname. Show the caller where to check.
/// </summary>
/// <remarks>
///   Run on the main thread on the committed code. A preview uses the original lines, after rollback
///   or before any edit for a namespace. Resolve only at whole-word matches and report when the search
///   had to stop early.
/// </remarks>
sealed class UsagesLeftBehind(RenameRequest request, SolutionRoot root)
{
   const int MaximumLines = 10;
   static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

   readonly RenameRequest _request = request;
   readonly SolutionRoot _root = root;
   readonly List<string> _lines = [];
   readonly SkippedElements _skipped = new();
   readonly Stopwatch _timer = Stopwatch.StartNew();

   public static IEnumerable<string> InCode(ISolution solution, RenameRequest request)
   {
      var usages = new UsagesLeftBehind(request, SolutionRoot.Of(solution));
      foreach(var file in OldName.CandidateFiles(solution, request.OldName))
      {
         if(usages.Stopped) break;
         usages._skipped.Guard(() => file.GetLocation().Name, () => usages.Check(file));
      }
      return usages.Lines();
   }

   bool Stopped => _lines.Count > MaximumLines || _timer.Elapsed >= Budget;

   void Check(IPsiSourceFile source)
   {
      if(source.GetLocation().IsEmpty) return;
      var document = source.Document;
      using var context = CompilationContexts.For(source);
      IFile? file = null;
      foreach(var index in OldName.Occurrences(document.GetText(), _request.OldName))
      {
         if(Stopped) return;
         file ??= PsiHelpers.GetPsiFile(source);
         if(file == null) return;
         var offset = new DocumentOffset(document, index);
         if(!UnresolvedAt(file, offset)) continue;
         var (line, _) = PsiHelpers.GetLineColumn(offset);
         var place = $"{_root.Relative(source.GetLocation().FullPath)}:{line}: {PsiHelpers.TruncateSnippet(PsiHelpers.LineText(document, line))}";
         if(!_lines.Contains(place)) _lines.Add(place);
      }
   }

   /// <summary>
   ///   A member of an unknown type may have no resolve error and still have no declared element.
   ///   A reference resolving to another overload or another symbol is accounted for.
   /// </summary>
   bool UnresolvedAt(IFile file, DocumentOffset offset)
   {
      var token = file.FindTokenAt(file.Translate(offset));
      if(token == null || PsiHelpers.IsLiteral(token) || token.GetContainingNode<IDocCommentBlock>() != null) return false;

      var found = false;
      foreach(var reference in file.FindReferencesAt(token.GetTreeTextRange()))
      {
         if(reference.GetName() != _request.OldName) continue;
         if(reference.Resolve().DeclaredElement != null) return false;
         found = true;
      }
      return found;
   }

   IEnumerable<string> Lines()
   {
      if(_lines.Count > 0)
      {
         var verb = _request.IsADryRun ? "would leave" : "left";
         yield return $"WARNING: the rename {verb} these usages of '{_request.OldName}' that Rider doesn't resolve. Check which refer to the renamed symbol.";
         for(var index = 0; index < Math.Min(MaximumLines, _lines.Count); index++) yield return "  " + _lines[index];
      }
      if(_lines.Count > MaximumLines) yield return $"  Showing only the first {MaximumLines} lines.";
      else if(Stopped) yield return $"WARNING: checking unresolved usages of '{_request.OldName}' stopped after one second. Some may be missing.";
      if(_skipped.Line is {} skipped) yield return "Checking unresolved usages, " + skipped;
   }
}
