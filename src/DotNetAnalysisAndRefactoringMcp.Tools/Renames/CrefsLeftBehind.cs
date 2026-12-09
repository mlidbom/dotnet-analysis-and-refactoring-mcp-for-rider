#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.Util;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   The crefs in doc comments that still name what a rename renamed by its old name, and that ReSharper doesn't
///   resolve: its rename changes the references it finds, so it left these as they were. Each is a line of the answer.
/// </summary>
/// <remarks>
///   <para>
///     On 2026-12-02 a ClaudeTooling rename left four crefs, which only its build then found. Three named an interface
///     nested in an interface through a sibling of the type they document, which the compiler resolves and ReSharper
///     reports as unresolved. One named an enum in the doc comment of a JSON source-generation context, where the
///     compiler and ReSharper alike resolve it to the property the generator writes for the enum, of the same name: the
///     generator renames that property once the enum is renamed, and the cref then names nothing.
///   </para>
///   <para>
///     So a cref on a <c>///</c> line is read as text: it is left behind when one of its names is the old name and no
///     reference of ReSharper's there resolves to something written by hand. One that ReSharper didn't resolve before the
///     rename either is listed too, though it may name something else of that name.
///   </para>
/// </remarks>
sealed class CrefsLeftBehind
{
   static readonly Regex Cref = new("cref\\s*=\\s*\"([^\"]*)\"", RegexOptions.Compiled);

   static readonly Regex Name = new("[\\p{L}_][\\p{L}\\p{N}_]*", RegexOptions.Compiled);

   readonly IReadOnlyList<string> _places;

   readonly SkippedElements _skipped;

   CrefsLeftBehind(IReadOnlyList<string> places, SkippedElements skipped)
   {
      _places = places;
      _skipped = skipped;
   }

   /// <summary>Those in <paramref name="solution"/>'s source files after a rename of what was named <paramref name="oldName"/>.</summary>
   public static CrefsLeftBehind After(ISolution solution, string oldName)
   {
      var root = SolutionRoot.Of(solution);
      var skipped = new SkippedElements();
      List<string> places = [];
      foreach(var sourceFile in SourceFilesWithTheWord(solution, oldName))
         skipped.Guard(() => sourceFile.GetLocation().Name, () => places.AddRange(PlacesIn(sourceFile, oldName, root)));
      return new([.. places.Distinct()], skipped);
   }

   /// <summary>
   ///   The answer's lines for them: a warning, and each cref's line by its file and line number. None when there are
   ///   none.
   /// </summary>
   public IEnumerable<string> Lines()
   {
      if(_places.Count > 0)
      {
         yield return $"WARNING: the rename left {_places.Count} {(_places.Count == 1 ? "cref" : "crefs")} with the old name, "
                    + "which Rider doesn't resolve: fix by hand those that name the renamed symbol.";
         foreach(var place in _places) yield return "  " + place;
      }
      if(_skipped.Line is {} skippedLine) yield return "Checking the crefs, " + skippedLine;
   }

   /// <summary>The source files with <paramref name="word"/> in them, by ReSharper's word index, as its search for usages finds them.</summary>
   /// <remarks>
   ///   Until a fix the same day, it read every source file's text: on 2026-12-02 that took 116 s of Rider's main thread
   ///   for a rename in ClaudeTooling, as Rider loaded each file from disk.
   /// </remarks>
   static IEnumerable<IPsiSourceFile> SourceFilesWithTheWord(ISolution solution, string word) =>
      solution.GetPsiServices().WordIndex.GetFilesContainingAllSubwords(word).Where(file => file.IsValid());

   /// <summary>
   ///   Where the <c>///</c> lines of <paramref name="sourceFile"/> have a cref with <paramref name="oldName"/> among its
   ///   names, which no reference there resolves: its path and line number, and the line.
   /// </summary>
   /// <remarks>
   ///   Read from the file's text, so that a cref where ReSharper has no reference at all is found too.
   /// </remarks>
   static IEnumerable<string> PlacesIn(IPsiSourceFile sourceFile, string oldName, SolutionRoot root)
   {
      if(PsiHelpers.GetPsiFile(sourceFile) is not {} psiFile) yield break;
      var document = sourceFile.Document;
      var text = document.GetText();
      var resolved = ResolvedRangesNamed(oldName, psiFile);
      foreach(Match cref in Cref.Matches(text))
      {
         var value = cref.Groups[1];
         var range = new TextRange(value.Index, value.Index + value.Length);
         if(IsOnADocCommentLine(text, value.Index) && Names(value.Value, oldName) && !resolved.Any(it => it.IntersectsOrContacts(range)))
         {
            var (line, _) = PsiHelpers.GetLineColumn(new DocumentOffset(document, value.Index));
            yield return $"{root.Relative(sourceFile.GetLocation().FullPath)}:{line}: {PsiHelpers.LineText(document, line).Trim()}";
         }
      }
   }

   static bool IsOnADocCommentLine(string text, int index)
   {
      var lineStart = text.LastIndexOf('\n', index) + 1;
      return text.Substring(lineStart, index - lineStart).TrimStart().StartsWith("///", StringComparison.Ordinal);
   }

   static bool Names(string cref, string name) => Name.Matches(cref).Cast<Match>().Any(it => it.Value == name);

   /// <summary>The document ranges of the references named <paramref name="name"/> in the doc comments of <paramref name="psiFile"/> that resolve.</summary>
   static List<TextRange> ResolvedRangesNamed(string name, IFile psiFile)
   {
      List<TextRange> ranges = [];
      foreach(var block in psiFile.Descendants<IDocCommentBlock>())
         foreach(var node in block.ThisAndDescendants())
            foreach(var reference in node.GetReferences())
               if(reference.GetName() == name && ResolvesToCodeWrittenByHand(reference))
                  ranges.Add(reference.GetDocumentRange().TextRange);
      return ranges;
   }

   /// <summary>
   ///   Whether <paramref name="reference"/> resolves to an element that isn't only a source generator's, which goes on
   ///   being named so after the rename.
   /// </summary>
   static bool ResolvesToCodeWrittenByHand(IReference reference)
   {
      var result = reference.Resolve();
      if(result.ResolveErrorType != ResolveErrorType.OK && result.ResolveErrorType != ResolveErrorType.IGNORABLE) return false;
      List<IPsiSourceFile> sourceFiles = result.DeclaredElement is {} element ? [.. element.GetSourceFiles()] : [];
      return sourceFiles.Count == 0 || sourceFiles.Any(it => GeneratedFile.Of(it) == null);
   }
}
