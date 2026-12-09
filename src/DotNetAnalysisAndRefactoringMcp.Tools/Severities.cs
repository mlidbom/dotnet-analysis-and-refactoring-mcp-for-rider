#nullable enable
using System;
using System.Linq;
using JetBrains.ReSharper.Feature.Services.Daemon;

namespace DotNetAnalysisAndRefactoringMcp;

/// <summary>Inspection severities as the tools take and print them: "error", "warning", "suggestion", "hint", "info".</summary>
public static class Severities
{
   /// <summary>The severities a tool takes by their <see cref="Name"/>, as its <c>minSeverity</c>.</summary>
   static readonly Severity[] Parseable = { Severity.ERROR, Severity.WARNING, Severity.SUGGESTION, Severity.HINT, Severity.INFO };

   /// <summary>The severity whose <see cref="Name"/> <paramref name="name"/> is, in any case; nothing for an empty or unknown name.</summary>
   public static Severity? Parse(string? name) =>
      Parseable.Where(it => Name(it).Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase)).Select(it => (Severity?)it).FirstOrDefault();

   public static string Name(Severity severity) =>
      severity switch
      {
         Severity.ERROR       => "error",
         Severity.WARNING     => "warning",
         Severity.SUGGESTION  => "suggestion",
         Severity.HINT        => "hint",
         Severity.INFO        => "info",
         Severity.DO_NOT_SHOW => "none",
         _                    => "unknown"
      };

   /// <summary>
   ///   Whether <paramref name="severity"/> is <paramref name="minimum"/> or more important. The enum is ordered by
   ///   importance (DO_NOT_SHOW &lt; INFO &lt; HINT &lt; SUGGESTION &lt; WARNING &lt; ERROR).
   /// </summary>
   public static bool AtLeast(Severity severity, Severity minimum) => (int)severity >= (int)minimum;
}
