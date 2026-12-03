#nullable enable
using System;
using System.Linq;
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Feature.Services.Refactorings.Specific.Rename;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Pointers;
using JetBrains.ReSharper.Psi.Tree;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>A symbol selected before the first rename. Its declaration or caret is tracked through subsequent edits.</summary>
sealed class BatchRenameTarget
{
   readonly IDeclaredElementPointer<IDeclaredElement> _pointer;
   readonly DeclaredElementType _kind;
   readonly bool _tracksTheCaret;
   readonly bool _propertyDeclaredByAParameter;
   readonly RenameSite? _site;

   public BatchRenameTarget(ISolution solution, IDeclaredElement element, JObject arguments)
   {
      Arguments = arguments;
      if(arguments["filePath"]?.ToString() is {} requested)
         arguments["filePath"] = SolutionRoot.Of(solution).Absolute(requested);
      OriginalName = PsiHelpers.GetQualifiedName(element);
      _pointer = element.CreateElementPointer();
      _kind = element.GetElementType();
      var declaration = MainDeclaration.Of(element);
      if(declaration == null && element is IProperty && RenameRefactoringService.Instance.GetPrimevalDeclaredElement(element, null) is IParameter parameter)
      {
         declaration = MainDeclaration.Of(parameter);
         _propertyDeclaredByAParameter = declaration != null;
      }
      if(element is not INamedTupleComponent && declaration?.GetNameDocumentRange() is {} name && name.IsValid()
         && declaration.GetSourceFile() is {} declaredIn)
         _site = new RenameSite(declaredIn, name);
      else if(arguments["filePath"]?.ToString() is {} path && PsiHelpers.GetSourceFile(solution, path) is {} source)
      {
         var (offset, error) = DocumentPositions.OffsetOf(source.Document, arguments.Value<int>("line"), arguments.Value<int>("column"));
         if(error == null && PsiHelpers.NodeAt(source, offset) is {} node)
         {
            _site = new RenameSite(source, node.GetDocumentRange());
            _tracksTheCaret = true;
         }
      }
   }

   public string OriginalName { get; }
   public JObject Arguments { get; }

   public void BeforeEdit(ISolution solution) => _site?.TrackInCurrentDocument(solution);
   public void AfterEdit() => _site?.RememberEditedRange();
   public void Follow(RenamedFile file)
   {
      _site?.Follow(file);
      if(string.Equals(Arguments["filePath"]?.ToString(), file.From, StringComparison.OrdinalIgnoreCase))
         Arguments["filePath"] = file.To;
   }

   /// <summary>
   ///   A source target must still have its verified declaration or caret. Only a target without a source site
   ///   uses the SDK pointer. A named tuple component's refactoring needs the tracked caret itself.
   /// </summary>
   public IDeclaredElement? Current()
   {
      if(_site == null) return _pointer.FindDeclaredElement();
      if(_site.Current is not {} range) return null;
      var source = _site.Source;
      if(_tracksTheCaret)
      {
         var (line, column) = PsiHelpers.GetLineColumn(range.StartOffset);
         Arguments["line"] = line;
         Arguments["column"] = column;
         using var context = CompilationContexts.For(source);
         var node = PsiHelpers.NodeAt(source, range.TextRange.StartOffset);
         return node != null && PsiHelpers.GetDeclaredElement(node) is {} named && named.GetElementType() == _kind ? named : null;
      }

      var tree = PsiHelpers.GetPsiFile(source);
      var declaration = tree?.FindFirstDeclarationByNameRange(tree.Translate(range), exactRange: true);
      if(_propertyDeclaredByAParameter && declaration?.DeclaredElement is IParameter parameter)
         return parameter.GetContainingType()?.Properties.SingleOrDefault(it => it.ShortName == parameter.ShortName);
      return declaration?.DeclaredElement is {} element && element.GetElementType() == _kind ? element : null;
   }

   /// <summary>
   ///   This rename as a batch item of the code as it is now, for a caller to send again: at the position its declaration's
   ///   name or its caret has after the batch's earlier renames, in the file it is in now, or, with neither, by its current
   ///   name. Null once Rider no longer finds the symbol.
   /// </summary>
   /// <remarks>
   ///   A position, not the name the caller gave: an earlier rename may have renamed its type or namespace, and a
   ///   position names one symbol, where a qualified name may name a method's overloads.
   /// </remarks>
   public JObject? AsSentAgain()
   {
      if(Current() is not {} element) return null;
      var item = _site is { Current: {} range } ? At(_site.File, range) : ByName(element);
      item["newName"] = Arguments["newName"];
      return item;

      static JObject At(string file, DocumentRange range)
      {
         var (line, column) = PsiHelpers.GetLineColumn(range.StartOffset);
         return new JObject { ["filePath"] = file, ["line"] = line, ["column"] = column };
      }

      JObject ByName(IDeclaredElement named)
      {
         var byName = new JObject { ["symbolName"] = PsiHelpers.GetQualifiedName(named) };
         if(Arguments["kind"] is {} kind) byName["kind"] = kind;
         return byName;
      }
   }
}
