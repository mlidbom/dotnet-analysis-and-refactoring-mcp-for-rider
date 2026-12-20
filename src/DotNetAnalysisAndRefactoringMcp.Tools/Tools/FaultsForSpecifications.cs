using System;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   The faults a specification can have a tool call meet, by the call's <c>_meta</c>, in a Rider whose environment
///   allows them (<see cref="AllowedVariable"/>): Rider's main thread held as the call's work begins there, ReSharper's
///   module references taking longer to compute, delayed rescan answers or reloads, a missing MSBuild tracker method,
///   a shorter timeout, and an edit's save failing.
///   The sandbox can also hold background analysis across the reload before an inspection.
/// </summary>
/// <remarks>
///   <para>
///     On 2026-12-02 a rename hung four minutes on Rider's main thread, waiting for Rider's frontend to make a file
///     writable (<see cref="EditCall"/>). Nothing a specification can do to Rider reproduces that: an edit of a read-only
///     file, which has the frontend ask whether to make it writable, didn't hang (<c>tests/live_stuck_edit.py</c>,
///     2026-12-03). Holding the main thread as the work begins puts a call where that rename was: begun, and stuck.
///   </para>
///   <para>
///     The sandbox Rider and the private Rider of <c>tests/headless/verify_on_demand.py</c> are started with the variable
///     set; the everyday Riders and the standalone primary's are not.
///   </para>
/// </remarks>
sealed class FaultsForSpecifications
{
   /// <summary>The environment variable, set to <c>allowed</c>, of a Rider that lets calls meet these faults.</summary>
   public const string AllowedVariable = "DOTNET_ANALYSIS_AND_REFACTORING_MCP_FAULTS_FOR_SPECIFICATIONS";

   /// <summary>The key, in a call's <c>_meta</c>, of how many seconds Rider's main thread is held as the call's work begins there.</summary>
   public const string HoldKey = "dev.magnus.royder/holdTheMainThreadSeconds";

   /// <summary>
   ///   The key, in a call's <c>_meta</c>, of how many seconds the computing of ReSharper's module references before a
   ///   refactoring takes before it begins (<see cref="ReadinessForAnEdit"/>): as long as it took on its first use after a
   ///   cold open on 2026-12-03, which a specification's warm sandbox can't reproduce.
   /// </summary>
   public const string HoldTheModuleReferencesKey = "dev.magnus.royder/holdTheModuleReferencesSeconds";

   /// <summary>How long each rescan takes to answer, including answers that come after its individual timeout.</summary>
   public const string HoldRescanAnswersKey = "dev.magnus.royder/holdRescanAnswersSeconds";

   /// <summary>How long a reload takes at least, even for the sandbox's small solution.</summary>
   public const string HoldReloadKey = "dev.magnus.royder/holdReloadSeconds";

   /// <summary>A shorter limit for the shared check, independent of the call's timeout.</summary>
   public const string CheckTimeoutKey = "dev.magnus.royder/projectModelTimeoutSeconds";

   /// <summary>A Rider version without the MSBuild file tracker's protected hash comparison.</summary>
   public const string MissingTrackerMethodKey = "dev.magnus.royder/missingTrackerMethod";

   /// <summary>The key, in a call's <c>_meta</c>, of the call's timeout in seconds, instead of <see cref="ToolCall.TimeoutSeconds"/>.</summary>
   public const string TimeoutKey = "dev.magnus.royder/timeoutSeconds";

   /// <summary>
   ///   The key, in a call's <c>_meta</c>, of <c>true</c> when the call's save of each edit's files is to fail as it
   ///   begins, after Rider has applied the edit (<see cref="Disk.FailureAfterTheEdit"/>). This fails the
   ///   call's save even when Rider's own asynchronous write succeeds.
   /// </summary>
   public const string FailTheSaveKey = "dev.magnus.royder/failTheSave";

   const string ErrorCheckSecondsKey = "dev.magnus.royder/errorCheckSeconds";

   static readonly bool Allowed = Environment.GetEnvironmentVariable(AllowedVariable) == "allowed";

   FaultsForSpecifications(TimeSpan holdTheMainThread, TimeSpan holdTheModuleReferences, TimeSpan holdRescanAnswers,
                           TimeSpan holdReload, TimeSpan? checkTimeout, TimeSpan timeout, bool failTheSave, bool missingTrackerMethod, TimeSpan? errorCheckBudget)
   {
      HoldTheMainThread = holdTheMainThread;
      HoldTheModuleReferences = holdTheModuleReferences;
      HoldRescanAnswers = holdRescanAnswers;
      HoldReload = holdReload;
      CheckTimeout = checkTimeout;
      Timeout = timeout;
      FailTheSave = failTheSave;
      MissingTrackerMethod = missingTrackerMethod;
      ErrorCheckBudget = errorCheckBudget;
   }

   /// <summary>How long Rider's main thread is held as the call's work begins there: none, but for a specification's call.</summary>
   public TimeSpan HoldTheMainThread { get; }

   /// <summary>How much longer the computing of ReSharper's module references before a refactoring takes: none, but for a specification's call.</summary>
   public TimeSpan HoldTheModuleReferences { get; }

   /// <summary>How long to hold each answer from Rider's frontend, or zero to ask Rider as usual.</summary>
   public TimeSpan HoldRescanAnswers { get; }

   /// <summary>Minimum time between the rescan and the check accepting a completed reload.</summary>
   public TimeSpan HoldReload { get; }

   /// <summary>How soon a specification can make the shared check give up on Rider.</summary>
   public TimeSpan? CheckTimeout { get; }

   /// <summary>How long the call may take before it is answered, whatever its work is still doing.</summary>
   public TimeSpan Timeout { get; }

   /// <summary>Whether the call's save of each edit's files fails as it begins: never, but for a specification's call.</summary>
   public bool FailTheSave { get; }

   /// <summary>Whether <see cref="Disk.Restores.TrackedFileContent"/> should try to bind a missing comparison.</summary>
   public bool MissingTrackerMethod { get; }

   public TimeSpan? ErrorCheckBudget { get; }

   /// <summary>
   ///   Hold back the background daemon and mark the previous cycle complete, leaving
   ///   the real inspection results from before the reload in place.
   /// </summary>
   public bool HoldSolutionAnalysis { get; private init; }

   /// <summary>The faults the params of a <c>tools/call</c> ask for in their <c>_meta</c>, if this Rider allows them; else none.</summary>
   public static FaultsForSpecifications Of(JObject callParameters) =>
      new(Allowed ? Seconds(callParameters, HoldKey) ?? TimeSpan.Zero : TimeSpan.Zero,
          Allowed ? Seconds(callParameters, HoldTheModuleReferencesKey) ?? TimeSpan.Zero : TimeSpan.Zero,
          Allowed ? Seconds(callParameters, HoldRescanAnswersKey) ?? TimeSpan.Zero : TimeSpan.Zero,
          Allowed ? Seconds(callParameters, HoldReloadKey) ?? TimeSpan.Zero : TimeSpan.Zero,
          Allowed ? Seconds(callParameters, CheckTimeoutKey) : null,
          (Allowed ? Seconds(callParameters, TimeoutKey) : null) ?? TimeSpan.FromSeconds(ToolCall.TimeoutSeconds),
          Enabled(callParameters, FailTheSaveKey),
          Enabled(callParameters, MissingTrackerMethodKey),
          Allowed ? Seconds(callParameters, ErrorCheckSecondsKey) : null)
      {
         HoldSolutionAnalysis = Enabled(callParameters, "dev.magnus.royder/holdSolutionAnalysis")
      };

   static bool Enabled(JObject callParameters, string key) =>
      Allowed && callParameters?["_meta"]?[key] is { Type: JTokenType.Boolean } value && value.Value<bool>();

   static TimeSpan? Seconds(JObject callParameters, string key) =>
      callParameters?["_meta"]?[key] is { Type: JTokenType.Float or JTokenType.Integer } seconds ? TimeSpan.FromSeconds(seconds.Value<double>()) : null;
}
