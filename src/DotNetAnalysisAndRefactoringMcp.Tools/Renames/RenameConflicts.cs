#nullable enable
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Feature.Services.Refactorings;
using JetBrains.ReSharper.Feature.Services.Refactorings.Conflicts;
using JetBrains.ReSharper.Psi;

namespace DotNetAnalysisAndRefactoringMcp.Renames;

/// <summary>
///   The conflicts ReSharper reported for a rename, such as a usage it can't update correctly: each on a line of its
///   own for the answer, and whether one is an error, which refuses the rename.
/// </summary>
/// <remarks>
///   Read from the <see cref="RefactoringDriverWithConflicts"/> that collected them, inside the rename's transaction,
///   before a rollback.
/// </remarks>
sealed class RenameConflicts
{
   public HiddenProtectedMembers Hidden { get; } = new();

   /// <summary>The conflicts' and their parts' failures to be read, which cost only what failed.</summary>
   readonly SkippedElements _unreadable = new();

   /// <summary>
   ///   The conflicts <paramref name="driver"/> collected, each read once: what ReSharper fails to read of one counts
   ///   once in <see cref="UnreadableLine"/>.
   /// </summary>
   public RenameConflicts(RefactoringDriverWithConflicts driver, IDeclaredElement? renamed = null)
   {
      var lines = new List<string>();
      foreach(var conflict in driver.Conflicts.Where(it => it != null))
      {
         if(SiblingLambdaParameters.CanShareTheName(renamed, conflict)) continue;
         if(ExtensionMethodArguments.BindsToRenamedParameter(renamed, conflict)) continue;
         var isValid = _unreadable.Read(() => "whether a conflict is valid", () => (bool?)conflict.IsValid);
         if(isValid != false && Hidden.ConflictIn(conflict) is {} hiding)
         {
            lines.Add(hiding);
            HasAnError = true;
            continue;
         }
         lines.Add(LineOf(conflict, isValid));
         HasAnError |= conflict.Severity == ConflictSeverity.Error && isValid != false;
      }

      Lines = lines;
   }

   /// <summary>Each conflict on a line of its own: <c>error conflict: Containing type has the same name as the new name</c>.</summary>
   public IReadOnlyList<string> Lines { get; }

   /// <summary>
   ///   Whether ReSharper reports a valid conflict of <see cref="ConflictSeverity.Error"/>, such as "Usage of
   ///   IMemoryImageStateStore.ChangesCommittedElsewhere cannot be updated correctly".
   /// </summary>
   /// <remarks>
   ///   Rider shows such conflicts before it applies a rename, and its user chooses. Until 2026-11-24 the tool applied the
   ///   rename anyway: a <c>cref</c> lost its type qualifier, and the build warned CS1574 where the conflict had said.
   /// </remarks>
   public bool HasAnError { get; }

   /// <summary>The line saying what of the conflicts ReSharper failed to read, or <c>null</c> when it read them all.</summary>
   public string? UnreadableLine => _unreadable.Line;

   /// <summary>
   ///   <paramref name="conflict"/>'s line, saying so when <paramref name="isValid"/> is false; a validity ReSharper failed
   ///   to read is taken as valid.
   /// </summary>
   string LineOf(IConflict conflict, bool? isValid)
   {
      var description = _unreadable.Read(() => "a conflict's description", () => conflict.Description) ?? "[its description couldn't be read]";
      return $"{Name(conflict.Severity)} conflict: {description}{(isValid == false ? " [no longer valid]" : "")}";
   }

   /// <summary>The word the answer says <paramref name="severity"/> by: <c>error</c> or <c>warning</c>.</summary>
   static string Name(ConflictSeverity severity) =>
      severity switch
      {
         ConflictSeverity.Error   => "error",
         ConflictSeverity.Warning => "warning",
         _                        => severity.ToString()
      };
}
