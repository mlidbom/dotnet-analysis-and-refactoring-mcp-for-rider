#nullable enable
using System;
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Pointers;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   A symbol selected before the first rename. ReSharper's pointer tracks edits to its declaration.
///   When Rider renames its file, the new file has a new document and the pointer loses its declaration.
///   The declaration's name range, tracked through the preceding edits, identifies it in that new document.
/// </summary>
sealed class BatchRenameTarget
{
   IDeclaredElementPointer<IDeclaredElement>? _pointer;
   IRangeMarker? _declarationName;
   string? _file;
   bool _fileWasRenamed;
   readonly DeclaredElementType _kind;

   public BatchRenameTarget(IDeclaredElement element)
   {
      OriginalName = PsiHelpers.GetQualifiedName(element);
      _kind = element.GetElementType();
      Bind(element);
   }

   public string OriginalName { get; }
   public IDeclaredElement? Current => _pointer?.FindDeclaredElement();

   void Bind(IDeclaredElement element)
   {
      _pointer = element.CreateElementPointer();
      var declaration = MainDeclaration.Of(element);
      if(declaration == null) return;
      var range = declaration.GetNameDocumentRange();
      if(!range.IsValid()) return;
      _declarationName = range.CreateRangeMarker();
      _file = declaration.GetSourceFile()?.GetLocation().FullPath;
   }

   public void Follow(RenamedFile file)
   {
      if(!string.Equals(_file, file.From, StringComparison.OrdinalIgnoreCase)) return;
      _file = file.To;
      _fileWasRenamed = true;
   }

   /// <summary>
   ///   Binds the pointer to the same declaration in its new file before another refactoring can shift its range.
   ///   Only an exact declaration name range of the original kind can replace the lost pointer.
   /// </summary>
   public void RebindAfterFileRename(ISolution solution)
   {
      if(!_fileWasRenamed) return;
      _fileWasRenamed = false;
      _pointer = null;
      if(_declarationName?.Range is not { IsValid: true } range || PsiHelpers.GetSourceFile(solution, _file) is not {} source) return;
      if(PsiHelpers.GetPsiFile(source) is not {} tree || range.EndOffset > source.Document.GetTextLength()) return;
      var declaration = tree.FindFirstDeclarationByNameRange(tree.Translate(new DocumentRange(source.Document, range)), exactRange: true);
      if(declaration?.DeclaredElement is {} element && element.GetElementType() == _kind) Bind(element);
   }
}
