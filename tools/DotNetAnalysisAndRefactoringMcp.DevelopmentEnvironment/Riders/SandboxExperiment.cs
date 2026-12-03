using System.Diagnostics;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   An experiment with the sandbox Rider from one checkout, from the development tools' <c>sandbox start</c> to their
///   <c>sandbox stop</c>: a keeper process holds the <see cref="SandboxTurn"/> for it throughout. Another checkout's run
///   of the specifications, or its commands, then wait for the experiment to end, instead of stopping its sandbox or
///   installing their own build between its calls. The commands from the experiment's own checkout run within it.
/// </summary>
/// <remarks>
///   <para>
///     Until 2026-12-03 the commands held the turn only while they ran. That day another checkout's run of the
///     specifications twice took the turn between an experiment's calls, stopped its sandbox and installed its own build,
///     which cost the experiment about 30 minutes.
///   </para>
///   <para>
///     It ends by <see cref="Until"/> at the latest, when the keeper stops the sandbox Riders and exits, which ends the
///     turn: a forgotten experiment holds neither the turn nor the sandbox's gigabytes for longer. It ends sooner when
///     <see cref="End"/> ends it, and when the sandbox Rider has been gone for <see cref="HowLongTheSandboxMayBeGone"/>,
///     such as after a crash.
///   </para>
/// </remarks>
public sealed class SandboxExperiment
{
   /// <summary>How long an experiment lasts at the most, unless its <c>sandbox start</c> gives another length.</summary>
   /// <remarks>
   ///   Long enough for a session of measuring and changing the build in between. A run of the specifications that waits
   ///   behind it waits that long at the most, and the time is counted out of its patience (<see cref="SandboxTurn.Take"/>).
   /// </remarks>
   public static TimeSpan UsualLength { get; } = TimeSpan.FromHours(1);

   /// <summary>
   ///   How long the keeper goes on holding the turn while the sandbox Rider doesn't run: through the restart of a
   ///   <c>sandbox install</c> that installs the plugin, or of a <c>sandbox start</c> that opens a solution it doesn't
   ///   trust yet.
   /// </summary>
   static readonly TimeSpan HowLongTheSandboxMayBeGone = TimeSpan.FromMinutes(1);

   static readonly TimeSpan HowOftenTheKeeperLooks = TimeSpan.FromSeconds(10);

   readonly SandboxTurnHolder _keeper;

   SandboxExperiment(SandboxTurnHolder keeper) => _keeper = keeper;

   /// <summary>The time by which it ends at the latest.</summary>
   public DateTime Until => _keeper.Until!.Value;

   /// <summary>
   ///   The experiment from this checkout, the repository these development tools were built from, if one holds the turn.
   /// </summary>
   public static SandboxExperiment? OfThisCheckout() =>
      SandboxTurn.Holder() is { Until: not null } holder && holder.WhatFor == WhatItIsFor ? new SandboxExperiment(holder) : null;

   /// <summary>
   ///   Begins an experiment from this checkout, which lasts <paramref name="length"/> at the most, from when it gets the
   ///   turn: takes the turn, waiting for it as every process does, and passes it to the keeper that
   ///   <paramref name="startTheKeeper"/> starts, given the time by which the experiment ends.
   /// </summary>
   /// <remarks>
   ///   The keeper is a process the development tools start, which calls <see cref="Keep"/>. It holds the turn from before
   ///   the sandbox starts, so that no run of the specifications can take it in between. One that didn't get the turn is
   ///   ended at once: at the experiment's end it would stop the sandbox Riders of whoever holds the turn then.
   /// </remarks>
   public static SandboxExperiment Begin(TimeSpan length, Func<DateTime, Process> startTheKeeper)
   {
      using var turn = SandboxTurn.Take(WhatItIsFor, length);
      using var keeper = startTheKeeper(turn.Until!.Value);
      try
      {
         return new SandboxExperiment(turn.PassTo(keeper));
      }
      catch
      {
         keeper.Kill();
         throw;
      }
   }

   /// <summary>Ends it: stops the sandbox Riders, and then its keeper, which ends the turn.</summary>
   public void End()
   {
      StopTheSandboxRiders();
      if(Process.GetProcesses().SingleOrDefault(it => it.Id == _keeper.ProcessId) is not {} keeper) return; // It ended by itself meanwhile.
      keeper.Kill();
      keeper.WaitForExit();
   }

   /// <summary>
   ///   What the keeper does, in a process of its own, while it holds the turn: it waits until <paramref name="until"/>,
   ///   then stops the sandbox Riders and returns, which ends its process and the turn. It returns sooner once the
   ///   sandbox Rider has been gone for <see cref="HowLongTheSandboxMayBeGone"/>.
   /// </summary>
   public static void Keep(DateTime until)
   {
      var sandbox = new SandboxRider(RiderInstallation.OfThisUser());
      var lastSeenRunning = DateTime.Now;
      while(DateTime.Now < until)
      {
         if(sandbox.IsRunning) lastSeenRunning = DateTime.Now;
         else if(DateTime.Now - lastSeenRunning > HowLongTheSandboxMayBeGone) return;
         Thread.Sleep(HowOftenTheKeeperLooks);
      }

      StopTheSandboxRiders();
   }

   public override string ToString() => $"the experiment from this checkout, which holds the sandbox turn until {Until:HH:mm}";

   /// <summary>What the turn is for, in its holder's line: an experiment from this checkout, by its folder.</summary>
   static string WhatItIsFor => $"an experiment with the sandbox Riders from {RepositoryRoot.Folder}";

   static void StopTheSandboxRiders()
   {
      var rider = RiderInstallation.OfThisUser();
      SandboxRider.ThePeer(rider).Stop();
      new SandboxRider(rider).Stop();
   }
}
