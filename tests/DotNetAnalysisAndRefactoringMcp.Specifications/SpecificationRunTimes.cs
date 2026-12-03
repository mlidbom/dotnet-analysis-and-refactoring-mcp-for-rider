using System.Diagnostics;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;
using static System.FormattableString;

namespace DotNetAnalysisAndRefactoringMcp.Specifications;

/// <summary>
///   How long a run of the specifications took, step by step, from waiting for the sandbox turn to stopping the sandbox
///   Rider: a line for each run in <see cref="SandboxRider.SpecificationRunsLog"/>. It shows what a change to the fixture
///   solution or to the setup costs every run, which the run's own time doesn't, as that includes the wait for another
///   checkout's run.
/// </summary>
sealed class SpecificationRunTimes
{
   readonly DateTimeOffset _began = DateTimeOffset.Now;
   readonly Stopwatch _clock = Stopwatch.StartNew();
   readonly List<(string Step, TimeSpan Took)> _steps = [];
   TimeSpan _lastStepEnded;

   /// <summary>Notes that <paramref name="step"/> took the time since the step before it ended, or since the run began.</summary>
   public void Took(string step)
   {
      var now = _clock.Elapsed;
      _steps.Add((step, now - _lastStepEnded));
      _lastStepEnded = now;
   }

   /// <summary>Appends the run's line to <paramref name="log"/>: when it began, in which repository, and each step's time.</summary>
   public void AppendTo(string log, string repository) =>
      File.AppendAllLines(log, [Invariant($"{_began:yyyy-MM-dd HH:mm:ss} {repository}: {string.Join(", ", _steps.Select(it => Invariant($"{it.Step} {it.Took.TotalSeconds:0.0} s")))}")]);
}
