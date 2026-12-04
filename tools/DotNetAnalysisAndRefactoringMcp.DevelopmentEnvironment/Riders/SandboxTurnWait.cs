namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   One waiter's patience as it watches its place in line and the holder of <see cref="SandboxTurn"/>.
///   A new holder or fewer waiters ahead gives it another full wait, starting after any promised end time.
/// </summary>
sealed class SandboxTurnWait(TimeSpan patience, TimeProvider clock)
{
   readonly TimeSpan _patience = patience;
   readonly TimeProvider _clock = clock;
   (int Position, string? Holder)? _lastSeen;
   long _lastProgress;
   TimeSpan _timeAllowed;

   /// <summary>Reports progress, or throws once the same position and holder have exhausted the waiter's patience.</summary>
   public void StillWaiting(int position, string? holder)
   {
      if(_lastSeen != (position, holder))
      {
         _lastSeen = (position, holder);
         _lastProgress = _clock.GetTimestamp();
         var until = holder is null ? null : SandboxTurnHolder.FromLine(holder)?.Until;
         var promisedWait = until?.ToUniversalTime() - _clock.GetUtcNow().UtcDateTime;
         _timeAllowed = _patience + (promisedWait > TimeSpan.Zero ? promisedWait.Value : TimeSpan.Zero);
         Console.Error.WriteLine($"Waiting for the sandbox turn at position {position}. {DescribeHolder(holder)}");
      }
      else if(_clock.GetElapsedTime(_lastProgress) >= _timeAllowed)
         throw new TimeoutException($"Gave up at {_clock.GetLocalNow():HH:mm} waiting for the sandbox turn ({SandboxTurn.TheFile}) at position {position}. {DescribeHolder(holder)}");
   }

   static string DescribeHolder(string? holder) => holder is null ? "Nobody holds it." : $"Held by {holder}.";
}
