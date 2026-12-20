#nullable enable
using System;
using System.Collections.Generic;
using DotNetAnalysisAndRefactoringMcp.Disk;
using DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;
using DotNetAnalysisAndRefactoringMcp.Tools;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches;

/// <summary>
///   A symbol a <see cref="RenameBatch"/> resolved before its first rename, with the batch item that renames it. Its
///   <see cref="ITargetTracker"/> finds it again after the renames before it.
/// </summary>
sealed class BatchRenameTarget
{
   readonly ITargetTracker _tracker;

   public BatchRenameTarget(ISolution solution, IDeclaredElement element, JObject arguments)
   {
      Arguments = arguments;
      if(arguments["filePath"]?.ToString() is {} requested)
         arguments["filePath"] = SolutionRoot.Of(solution).Absolute(requested);
      OriginalName = PsiHelpers.GetQualifiedName(element);
      DestinationFolders = RenameSymbolTool.FoldersOf(element);
      _tracker = TrackerOf(solution, element, arguments);
   }

   public string OriginalName { get; }
   public IReadOnlyCollection<string> DestinationFolders { get; }
   public JObject Arguments { get; }
   public RenameSite? Site => _tracker.Site;

   /// <summary>A previous item supplied exactly the requested label. Verify the saved file before reporting it.</summary>
   public string? AlreadyRenamed() =>
      Site is { LastRename: {} rename } site && rename.Label == Arguments.Value<string>("newName") && site.Matches(DiskText.Now(site.File))
         ? $"{OriginalName} was already renamed by item {rename.Item} to {rename.Label}."
         : null;

   public void Follow(RenamedFile file)
   {
      Site?.Follow(file);
      if(string.Equals(Arguments["filePath"]?.ToString(), file.From, StringComparison.OrdinalIgnoreCase))
         Arguments["filePath"] = file.To;
   }

   /// <summary>The item at the position just before its own rename, after all earlier renames.</summary>
   public JObject? BeforeRename { get; private set; }

   public IDeclaredElement? ForRename()
   {
      var current = _tracker.Current();
      if(current != null) BeforeRename = AsSentAgain();
      return current;
   }

   /// <summary>
   ///   This rename as a batch item of the code as it is now, for a caller to send again: at the position its declaration's
   ///   name, its parameter's or its caret has after the batch's earlier renames, in the file it is in now, or, with none
   ///   of them, by its current name. Null once Rider no longer finds the symbol.
   /// </summary>
   /// <remarks>
   ///   A position, not the name the caller gave: an earlier rename may have renamed its type or namespace, and a
   ///   position names one symbol, where a qualified name may name a method's overloads.
   /// </remarks>
   public JObject? AsSentAgain()
   {
      if(_tracker.ArgumentsThatResolveItNow() is not {} item) return null;
      item["newName"] = Arguments["newName"];
      if(Arguments["renameParameterInHierarchy"] is {} hierarchy) item["renameParameterInHierarchy"] = hierarchy;
      return item;
   }

   /// <summary>
   ///   The way to find <paramref name="element"/> again: by its declaration's name, or a positional record property's
   ///   parameter's; else by the caret <paramref name="arguments"/> give; else by ReSharper's pointer. A named tuple
   ///   element is found by its caret, from which its rename starts.
   /// </summary>
   static ITargetTracker TrackerOf(ISolution solution, IDeclaredElement element, JObject arguments)
   {
      if(element is not INamedTupleComponent)
      {
         if(DeclarationNameTracker.Of(element) is {} declarationName) return declarationName;
         if(PositionalPropertyTracker.Of(element) is {} positionalProperty) return positionalProperty;
      }
      if(CaretTracker.Of(solution, element, arguments) is {} caret) return caret;
      return new ElementPointerTracker(element, arguments["kind"]);
   }
}
