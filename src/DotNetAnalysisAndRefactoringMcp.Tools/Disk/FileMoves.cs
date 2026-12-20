#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JetBrains.ProjectModel;
using JetBrains.ReSharper.Psi;
using JetBrains.Util;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   Files an edit moves, moved on disk once Rider has saved the edit, as <c>git mv</c> would, and Rider's project model
///   brought up to date with them before the answer: the next call finds each file where it went.
/// </summary>
/// <remarks>
///   <para>
///     On disk, not through the project model: a file that the project model moved into a folder new to it became a
///     link in an SDK-style project file (<c>&lt;Compile Update="…"&gt;&lt;Link&gt;</c>), as MSBuild's evaluation, from
///     which Rider's model of such a project comes, didn't have the folder yet (2026-11-15). On disk, the project's
///     globbing takes the file in where it is.
///   </para>
///   <para>
///     A file moved before Rider has written the edit would leave the edit behind.
///     <see cref="Renames.FilesNamedAfterTheRenamedTypes"/> reports its own moves in the list of changed files.
///   </para>
/// </remarks>
sealed class FileMoves(ISolution solution)
{
   static readonly TimeSpan HowLongRiderMayTakeToSeeIt = TimeSpan.FromSeconds(10);
   static readonly TimeSpan BetweenChecks = TimeSpan.FromMilliseconds(100);

   readonly ISolution _solution = solution;

   /// <summary>
   ///   Makes <paramref name="moves"/> for verified files of <paramref name="saved"/> and waits until Rider's
   ///   project model has each file where it went. What became of each, for the answer.
   /// </summary>
   public async Task<List<string>> Make(IReadOnlyList<FileMove> moves, SavedEdit saved, McpToolExecution execution, SolutionRoot root, bool reportedByEdit)
   {
      foreach(var move in moves) move.Make(saved);
      var made = moves.Where(it => it.Made).ToList();
      var unseen = await WhatRiderDoesntSeeYet(made, execution).ConfigureAwait(false);
      var outcomes = new List<string>();
      foreach(var move in moves)
      {
         var destination = root.Relative(move.To);
         if(unseen.Contains(move))
            outcomes.Add($"Moved the file to {destination}, which Rider's project model hadn't taken in within {HowLongRiderMayTakeToSeeIt.TotalSeconds:0} s.");
         else if(!reportedByEdit)
            outcomes.Add(move.Made ? $"Moved the file to {destination}." : $"The file wasn't moved to {destination}: {move.Refusal}.");
      }
      return outcomes;
   }

   /// <summary>Those of <paramref name="made"/> that Rider's project model doesn't yet have where they went.</summary>
   /// <remarks>
   ///   Not also gone from where they were: in 1 of 80 moves the model had the file at its new path at once, and still
   ///   at its old one 10 s later, though it had let it go when asked a minute after (2026-11-15). The next call needs the
   ///   new path.
   /// </remarks>
   async Task<List<FileMove>> WhatRiderDoesntSeeYet(List<FileMove> made, McpToolExecution execution)
   {
      if(made.Count == 0) return [];
      await execution.Rescans.Request([.. made.SelectMany(it => new[] { it.From, it.To, Path.GetDirectoryName(it.From)!, Path.GetDirectoryName(it.To)! }).Distinct()])
                     .ConfigureAwait(false);
      var deadline = DateTime.UtcNow + HowLongRiderMayTakeToSeeIt;
      while(true)
      {
         var unseen = await execution.Read(() => made.Where(it => !IsInTheProjectModel(it)).ToList()).ConfigureAwait(false);
         if(unseen.Count == 0 || DateTime.UtcNow >= deadline)
            return unseen;
         await Task.Delay(BetweenChecks, execution.Lifetime).ConfigureAwait(false);
      }
   }

   /// <summary>A previous checkout's file can still be registered at the destination with different text.</summary>
   bool IsInTheProjectModel(FileMove move) =>
      _solution.FindProjectItemsByLocation(VirtualFileSystemPath.Parse(move.To, InteractionContext.SolutionContext))
               .OfType<IProjectFile>().Where(it => !it.IsMissing)
               .Any(it => it.ToSourceFiles().FirstOrDefault()?.Document.GetText() == move.MovedText);
}
