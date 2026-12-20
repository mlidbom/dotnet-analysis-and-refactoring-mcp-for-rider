#nullable enable
using System;
using DotNetAnalysisAndRefactoringMcp.Disk;
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.Util;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>
///   A source range that follows edits within a refactoring, and survives Rider reparsing or renaming the file
///   between refactorings. A saved offset transfers to another document only while the whole text still matches.
/// </summary>
sealed class RenameSite(IPsiSourceFile source, DocumentRange original, bool tupleElement = false)
{
   public string File { get; private set; } = source.GetLocation().FullPath;
   public IPsiSourceFile Source { get; private set; } = source;
   readonly bool _tupleElement = tupleElement;
   IDocument _document = original.Document;
   string _text = original.Document.GetText();
   TextRange _range = original.TextRange;
   (int Line, int Column)? _position = PsiHelpers.GetLineColumn(original.StartOffset);
   IRangeMarker? _marker;
   TupleLabelSite? _label;

   /// <summary>The batch item that changed this tuple label, including a change propagated from another declaration.</summary>
   public (int Item, string Label)? LastRename { get; private set; }

   /// <summary>
   ///   Where the last rename left the site, captured before Rider could reload an older copy during the save.
   ///   A retry can use it once <see cref="Matches"/> confirms the whole text on disk.
   /// </summary>
   public (int Line, int Column)? Position => _range.IsValid && _range.Length > 0 ? _position : null;

   public bool Matches(DiskText file) => file.Holds(_text);

   /// <summary>The site of <paramref name="declaration"/>'s name; null when it has no valid name range or no source file.</summary>
   public static RenameSite? AtTheNameOf(IDeclaration declaration)
   {
      var name = declaration.GetNameDocumentRange();
      return name.IsValid() && declaration.GetSourceFile() is {} declaredIn ? new RenameSite(declaredIn, name) : null;
   }

   public DocumentRange? Current => _marker?.DocumentRange is {} range && range.IsValid() ? range : null;

   /// <summary>The declaration whose name is exactly this site's range now, if any.</summary>
   public IDeclaration? DeclarationNamedHere()
   {
      if(Current is not {} range) return null;
      var tree = PsiHelpers.GetPsiFile(Source);
      return tree?.FindFirstDeclarationByNameRange(tree.Translate(range), exactRange: true);
   }

   /// <summary>Starts tracking the range before the next rename gets to change this file.</summary>
   public void TrackInCurrentDocument(ISolution solution)
   {
      _marker = null;
      if(!_range.IsValid || PsiHelpers.GetSourceFile(solution, File) is not {} current || current.Document.GetText() != _text) return;
      Source = current;
      _document = current.Document;
      _marker = _range.CreateRangeMarker(_document);
      if(_tupleElement) _label = TupleLabelSite.At(PsiHelpers.NodeAt(current, _range.StartOffset));
   }

   /// <summary>
   ///   Captures the range inside the edit's transaction, before commit can invalidate the marker.
   ///   The next edit recreates it only if the whole document still matches.
   /// </summary>
   public void RememberEditedRange(int itemNumber, RenameRequest request)
   {
      if(_marker == null) return;
      var text = _document.GetText();
      if(text == _text) return;
      var label = _label?.AfterTypeReplacement(request);
      if(label is { Renamed: true }) LastRename = (itemNumber, request.NewName);
      _range = label?.Range ?? _marker.Range;
      _position = _range.IsValid && _range.Length > 0 ? PsiHelpers.GetLineColumn(new DocumentOffset(_document, _range.StartOffset)) : null;
      _text = text;
   }

   public void Follow(RenamedFile file)
   {
      if(string.Equals(File, file.From, StringComparison.OrdinalIgnoreCase)) File = file.To;
   }
}
