using System.Globalization;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentTools;

/// <summary>A length of time as the commands take it, such as <c>30m</c>, <c>2h</c> or <c>1d</c>.</summary>
static class Durations
{
   /// <summary>The length of time <paramref name="text"/> names, in minutes, hours or days; null when it names none.</summary>
   public static TimeSpan? Of(string text)
   {
      if(text.Length < 2 || !double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount)) return null;

      return text[^1] switch
      {
         'm' => TimeSpan.FromMinutes(amount),
         'h' => TimeSpan.FromHours(amount),
         'd' => TimeSpan.FromDays(amount),
         _ => null
      };
   }
}
