#nullable enable
using System;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   How long the caller of a tool waits for its answer, counted from when the tools take up the call. The standalone
///   primary says, in the call's <c>_meta</c>: what is left of its own deadline when it forwards the call. Other callers
///   are taken to wait about a minute, as MCP clients do.
/// </summary>
/// <remarks>
///   An <see cref="EditCall"/> that Rider hasn't begun on its main thread by <see cref="EditMustBeginWithin"/> is
///   cancelled, and answered so. So a caller whose deadline passes with no answer knows the edit has begun, and may still
///   land: the standalone primary answers so then.
/// </remarks>
/// <remarks>Shared with the standalone primary, which compiles it in, to write the deadline into the calls it forwards.</remarks>
public sealed class CallersDeadline
{
   /// <summary>The key of the deadline, in seconds, in the <c>_meta</c> of a <c>tools/call</c>'s params.</summary>
   public const string MetaKey = "dev.magnus.royder/answerWithinSeconds";

   /// <summary>The deadline of a caller that doesn't say: Claude Code gives up on a call after 60 seconds.</summary>
   static readonly TimeSpan Usual = TimeSpan.FromSeconds(55);

   /// <summary>How long before the deadline an edit that hasn't begun is cancelled, for its answer to arrive in time.</summary>
   static readonly TimeSpan Margin = TimeSpan.FromSeconds(5);

   CallersDeadline(TimeSpan within) => Within = within;

   /// <summary>How long after the tools take up the call the caller gives up waiting.</summary>
   public TimeSpan Within { get; }

   /// <summary>
   ///   How long an edit may take to begin on Rider's main thread before it is cancelled: <see cref="Margin"/> before the
   ///   deadline, or half of a deadline too short for that.
   /// </summary>
   public TimeSpan EditMustBeginWithin => Within > Margin + Margin ? Within - Margin : TimeSpan.FromTicks(Within.Ticks / 2);

   /// <summary>The deadline that the params of a <c>tools/call</c> give in their <c>_meta</c>, or the usual one.</summary>
   public static CallersDeadline Of(JObject? callParameters) =>
      callParameters?["_meta"]?[MetaKey] is { Type: JTokenType.Float or JTokenType.Integer } seconds && seconds.Value<double>() >= 0
         ? new CallersDeadline(TimeSpan.FromSeconds(seconds.Value<double>()))
         : new CallersDeadline(Usual);

   /// <summary>The <c>_meta</c> of a <c>tools/call</c>'s params that gives the tools a deadline <paramref name="within"/> from now.</summary>
   public static JObject Meta(TimeSpan within) => new() { [MetaKey] = Math.Round(Math.Max(0, within.TotalSeconds), 1) };
}
