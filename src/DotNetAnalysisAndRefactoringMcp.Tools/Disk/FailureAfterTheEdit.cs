#nullable enable
using System.Collections.Generic;
using System.Linq;
using DotNetAnalysisAndRefactoringMcp.Tools;

namespace DotNetAnalysisAndRefactoringMcp.Disk;

/// <summary>
///   A failure in the call's save of an edit's files, or in moving them, which comes once Rider has applied the edit: the
///   files on disk may or may not hold it. The answer warns of it, with the edit's result.
/// </summary>
/// <remarks>
///   Until 2026-12-10 such a failure answered a single edit's call with the tool's error alone, and the agent read that
///   the edit had failed, though it had landed in Rider: Royder never says an edit failed while it can still land
///   (<see cref="EditCall"/>). A batch's rename was already answered with its result and a warning.
/// </remarks>
sealed class FailureAfterTheEdit(string line, IReadOnlyList<string> files)
{
   /// <summary>The failure, as one line (<see cref="ToolFailure"/>).</summary>
   public string Line { get; } = line;

   /// <summary>The files to check on disk: those the edit changed, and where it moves files, the places it moves them to.</summary>
   public IReadOnlyList<string> Files { get; } = files;

   /// <summary>Files verified on disk after a failed write, or null if verification itself failed.</summary>
   public IReadOnlyList<string>? Written { get; private init; }

   public static FailureAfterTheEdit WritingFailed(List<DocumentNotSaved> failed, List<string> written) =>
      new("Writing failed", [.. failed.Select(it => it.File)]) { Written = written };
}
