namespace Royder.Primary.Worktrees;

/// <summary>
///   The solution of a worktree that the private Rider has open, or is opening: the one solution it serves the worktree
///   with, which the worktree's calls go to.
/// </summary>
/// <remarks>
///   The private Rider serves a worktree one solution at a time, and a call for another doesn't switch it: a main
///   checkout whose aigents name different solutions, such as Compze's twenty, would have them opened one after the
///   other again and again. Until 2026-12-10 a call for another solution closed the one open while Rider hadn't made it
///   ready, and was otherwise refused once it was, saying only which solution the worktree served.
/// </remarks>
sealed record OpenOrOpeningSolution(string Path, bool Opening)
{
   /// <summary>The refusal of a call for <paramref name="another"/> solution of the worktree, saying what to do instead.</summary>
   public InvalidOperationException RefusalOf(string another) =>
      new($"This worktree {(Opening ? "is opening" : "serves")} '{Path}' in Royder's private Rider, which serves one solution of a worktree at a time. "
        + $"Pass '{Path}' as solutionName, or call close_worktree with solutionPath '{Path}' first to open '{another}'.");
}
