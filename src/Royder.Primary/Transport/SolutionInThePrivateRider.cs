namespace Royder.Primary.Transport;

/// <summary>
///   The solution in the private Rider that a call is sent to, and how long the call waited for the private Rider to open
///   it, which counts toward the call's <see cref="AnswerDeadline"/>.
/// </summary>
/// <remarks>
///   On 2026-12-12 a find_usages in a Cloyt worktree waited about 50 of its 55 seconds for the solution to open, and
///   Rider answered it 2 seconds after the deadline. Told only to retry in a minute, the aigent gave up on Royder for its
///   task, though the solution was open by then.
/// </remarks>
sealed record SolutionInThePrivateRider(string Path, TimeSpan WaitedForItsOpening)
{
   /// <summary>
   ///   What the answer to a read that Rider hasn't answered by <paramref name="deadline"/> says to do: to retry it now,
   ///   when its wait for the opening took half the time or more, since the solution is open now.
   /// </summary>
   public string? RetryALateReadNow(AnswerDeadline deadline) =>
      WaitedForItsOpening < deadline.Within / 2
         ? null
         : $"Opening {System.IO.Path.GetFileName(Path)} for this call took {WaitedForItsOpening.TotalSeconds:0} of them. "
         + "It is open now, and the call goes on in Rider: retry it now.";
}
