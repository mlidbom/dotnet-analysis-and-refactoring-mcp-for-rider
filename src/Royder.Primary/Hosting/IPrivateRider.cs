using Royder.Primary.Transport;
using Royder.Primary.Worktrees;

namespace Royder.Primary.Hosting;

/// <summary>
///   The private Rider: the one Rider the primary runs for itself, with no window, in which it opens the solutions of
///   trusted worktrees that no desktop Rider has open. Its backend serves Royder's tools for them.
/// </summary>
interface IPrivateRider
{
   /// <summary>
   ///   Opens <paramref name="solutionPath"/>, a solution of <paramref name="checkout"/>, starting the private Rider if
   ///   it doesn't run. Returns its backend for the solution once it answers: the Royder server at the backend's own port,
   ///   which answers the worktree's calls. Tells <paramref name="waitsFor"/> what the open waits for, as it goes.
   /// </summary>
   /// <remarks>
   ///   Each of the private Rider's backends serves one solution, as a peer of the cluster whose base port the primary
   ///   holds (<see cref="PrivateRiderBasePort"/>), which it must hold before the private Rider starts.
   /// </remarks>
   Task<RiderEndpoint> OpenAsync(RegisteredWorktree checkout, string solutionPath, Action<string> waitsFor, CancellationToken cancellation);

   /// <summary>
   ///   Closes the project of <paramref name="solutionPath"/>, and discards its private settings when
   ///   <paramref name="discard"/>, as for a worktree Git removed or replaced. Returns once its backend and the
   ///   processes that backend started have exited.
   /// </summary>
   /// <remarks>
   ///   A close that keeps the private settings is refused while the solution file is gone: the private Rider saves
   ///   nothing for a project whose solution disappeared, and only discards it.
   /// </remarks>
   Task CloseAsync(string solutionPath, bool discard, CancellationToken cancellation);

   /// <summary>Stops the private Rider, if it runs.</summary>
   Task StopAsync(CancellationToken cancellation);

   /// <summary>
   ///   Ends the private Rider at once, if it runs, saving nothing: for an edit Rider is still applying past its time,
   ///   which would otherwise land whenever Rider got to it. Returns once its processes have ended.
   /// </summary>
   Task EndAtOnceAsync(CancellationToken cancellation);
}
