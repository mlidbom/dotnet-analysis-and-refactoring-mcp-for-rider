namespace Royder.Primary.Transport;

/// <summary>
///   The solution as one call sees it, from how long it waited for the private Rider to open the solution to whether
///   it had to end that Rider. Both waits count toward the call's <see cref="AnswerDeadline"/>.
/// </summary>
/// <remarks>
///   On 2026-12-12 a find_usages in a Cloyt worktree waited about 50 of its 55 seconds for the solution to open, and
///   Rider answered it 2 seconds after the deadline. Told only to retry in a minute, the aigent gave up on Royder for its
///   task, though the solution was open by then.
/// </remarks>
sealed class SolutionInThePrivateRider(string path, TimeSpan waitedForItsOpening)
{
   volatile bool _endingForUnansweredRescans;

   /// <summary>The absolute solution path sent to the backend.</summary>
   public string Path => path;

   /// <summary>
   ///   The tools have already cancelled the edit. If ending Rider takes past the answer deadline, the caller
   ///   must still hear that nothing was changed.
   /// </summary>
   public bool EndingForUnansweredRescans => _endingForUnansweredRescans;

   /// <summary>Records the tools' cancellation before waiting for the private Rider to end.</summary>
   public void EndingForAnUnresponsiveFrontend() => _endingForUnansweredRescans = true;

   /// <summary>
   ///   What the answer to a read that Rider hasn't answered by <paramref name="deadline"/> says to do: to retry it now,
   ///   when its wait for the opening took half the time or more, since the solution is open now.
   /// </summary>
   public string? RetryALateReadNow(AnswerDeadline deadline) =>
      waitedForItsOpening < deadline.Within / 2
         ? null
         : $"Opening {System.IO.Path.GetFileName(Path)} for this call took {waitedForItsOpening.TotalSeconds:0} of them. "
         + "It is open now, and the call goes on in Rider: retry it now.";
}
