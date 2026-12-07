namespace Royder.Primary.Specifications.Harness;

/// <summary>
///   The time of day the primary goes by: the system's, until a specification moves it ahead, past what the primary
///   waits out, such as the time a call whose answer it lost may still run in Rider. Its timers and the time it measures
///   with timestamps, such as how long a worktree has been idle, go on as the system's.
/// </summary>
sealed class MovableClock : TimeProvider
{
   long _aheadTicks;

   /// <summary>Moves the time of day ahead by <paramref name="time"/>.</summary>
   public void MovesAhead(TimeSpan time) => Interlocked.Add(ref _aheadTicks, time.Ticks);

   public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _aheadTicks));
}
