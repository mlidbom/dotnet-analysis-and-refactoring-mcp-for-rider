#nullable enable
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Renames.Batches.TargetTracking;

/// <summary>
///   Finds a <see cref="BatchRenameTarget"/> again after the renames before it in its <see cref="RenameBatch"/>, which
///   can move it along its line, rename its file, or have Rider parse its file anew.
/// </summary>
/// <remarks>
///   A target has one of four, chosen when the batch resolves its targets, by what Rider has of it:
///   <list type="bullet">
///     <item><see cref="DeclarationNameTracker"/>: the name in its declaration.</item>
///     <item><see cref="PositionalPropertyTracker"/>: for a positional record's property, the name of the parameter that declares it.</item>
///     <item><see cref="CaretTracker"/>: the caret the caller gave, which a named tuple element's rename needs.</item>
///     <item><see cref="ElementPointerTracker"/>: ReSharper's pointer to it, for a target with none of those.</item>
///   </list>
/// </remarks>
interface ITargetTracker
{
   /// <summary>The tracked source position, if the target has one.</summary>
   RenameSite? Site { get; }

   /// <summary>
   ///   Starts tracking the target in the documents as they are now, which the disk sync can have replaced since the
   ///   last rename, before the next rename gets to change them.
   /// </summary>
   void BeforeEdit(ISolution solution);

   /// <summary>Remembers where a rename left the target, while it still owns the main thread.</summary>
   void AfterEdit();

   /// <summary>Follows the target to the file a rename renamed its file to.</summary>
   void Follow(RenamedFile file);

   /// <summary>The target as Rider has it now; null once Rider no longer finds it.</summary>
   IDeclaredElement? Current();

   /// <summary>
   ///   The position captured before the save, or the current symbol and kind for a target without a site.
   ///   A caller offering the position for retry checks <see cref="RenameSite.Matches"/> first.
   /// </summary>
   JObject? ArgumentsThatResolveItNow();
}
