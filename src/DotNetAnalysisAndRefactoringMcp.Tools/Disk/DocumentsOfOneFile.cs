#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.DocumentModel;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Resources.Shell;
using JetBrains.Util;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   Rider's backend keeps a document of a file for each sproj item at its path, and its
///   <c>SharedDocumentsSynchronizer</c> keeps their texts equal. An edit that changes two of them differently is
///   brought into line here, before its transaction commits.
/// </summary>
/// <remarks>
///   A file can be a <c>None</c> item of one sproj and compile in another, as Compze's documentation examples do.
///   Renaming a method declared there changed its declaration in both documents, and its call only in the compiled
///   one. After the transaction, Rider copied one text over the other and asked on its main thread, in a modal
///   message box, whether to open the file. On 2026-12-20 a rename in the sandbox hung on that box until its call
///   timed out, and in the standalone primary's private Rider the save reported three documents of one file as
///   missing the edit.
/// </remarks>
static class DocumentsOfOneFile
{
   /// <summary>
   ///   Gives each of <paramref name="changed"/> the text of the one changed at the same path whose source file
   ///   declares its code to the code model, where the refactoring found its references.
   /// </summary>
   public static void Align(ISolution solution, IEnumerable<IDocument> changed)
   {
      foreach(var file in changed.GroupBy(it => it.Moniker, StringComparer.OrdinalIgnoreCase))
      {
         var documents = file.ToList();
         if(documents.Count < 2) continue;
         var compiled = documents.FirstOrDefault(it => it.GetPsiSourceFile(solution)?.Properties.ProvidesCodeModel == true) ?? documents[0];
         var text = compiled.GetText();
         using var writing = WriteLockCookie.Create();
         foreach(var other in documents.Where(it => it != compiled && it.GetText() != text))
            ReplaceTheDifference(other, text);
      }
   }

   /// <summary>Replaces the part of <paramref name="document"/>'s text that differs from <paramref name="text"/>.</summary>
   static void ReplaceTheDifference(IDocument document, string text)
   {
      var old = document.GetText();
      var start = 0;
      while(start < old.Length && start < text.Length && old[start] == text[start]) start++;
      var end = 0;
      while(end < old.Length - start && end < text.Length - start && old[old.Length - 1 - end] == text[text.Length - 1 - end]) end++;
      document.ReplaceText(new TextRange(start, old.Length - end), text.Substring(start, text.Length - start - end));
   }
}
