using System.Globalization;
using System.Text.RegularExpressions;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;

/// <summary>
///   Who holds the <see cref="SandboxTurn"/>: what for, which process, since when, and, for a holder that lets go by a
///   known time at the latest, until when. The holder writes it as a line in <see cref="SandboxTurn.TheFile"/>, which
///   those who wait for the turn read.
/// </summary>
/// <remarks>
///   The line without its end, <c>{WhatFor}, process {ProcessId}, since {Since}</c>, is the one the .NET Terminal Symbol
///   Linker's copy of the turn writes too. A holder that lets go by a known time, such as a
///   <see cref="SandboxExperiment"/>, ends it with <c>, until {Until}</c>: a process waiting for the turn doesn't count
///   the time until then against its patience.
/// </remarks>
public sealed partial record SandboxTurnHolder(string WhatFor, int ProcessId, DateTime Since, DateTime? Until)
{
   const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

   /// <summary>The line in <see cref="SandboxTurn.TheFile"/>.</summary>
   public string Line => $"{WhatFor}, process {ProcessId}, since {Written(Since)}" + (Until is {} until ? $", until {Written(until)}" : "");

   /// <summary>The holder that <paramref name="line"/> names, or null when it isn't such a line, as while a holder writes it.</summary>
   public static SandboxTurnHolder? FromLine(string line) =>
      TheLine().Match(line) is { Success: true } match
         ? new SandboxTurnHolder(match.Groups["whatFor"].Value,
                                 int.Parse(match.Groups["processId"].Value, CultureInfo.InvariantCulture),
                                 Read(match.Groups["since"].Value),
                                 match.Groups["until"].Success ? Read(match.Groups["until"].Value) : null)
         : null;

   public override string ToString() => Line;

   static string Written(DateTime time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

   static DateTime Read(string time) => DateTime.ParseExact(time, TimeFormat, CultureInfo.InvariantCulture);

   [GeneratedRegex(@"^(?<whatFor>.+), process (?<processId>\d+), since (?<since>\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)(, until (?<until>\d{4}-\d\d-\d\d \d\d:\d\d:\d\d))?$")]
   private static partial Regex TheLine();
}
