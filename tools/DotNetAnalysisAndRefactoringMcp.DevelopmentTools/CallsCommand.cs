using System.Globalization;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Riders;
using DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentTools;

/// <summary>
///   The <c>calls</c> command: how long the tool calls Royder recorded took, per tool, step by step, as
///   <see cref="ToolCallTimings"/> sums them. To see where calls' time goes, without reconstructing it from agents'
///   transcripts.
/// </summary>
static class CallsCommand
{
   /// <summary>
   ///   Prints the summary of the calls the <paramref name="options"/> select: the everyday Riders', or with
   ///   <c>--sandbox</c> the sandbox's; since a time, with <c>--since</c>; of one tool, with <c>--tool</c>. Returns
   ///   whether it understood the options.
   /// </summary>
   public static bool Run(EverydayRider everyday, SandboxRider sandbox, IReadOnlyList<string> options)
   {
      var file = everyday.ToolCallRecords;
      DateTimeOffset? since = null;
      string? tool = null;
      for(var at = 0; at < options.Count; at++)
      {
         switch(options[at])
         {
            case "--sandbox":
               file = sandbox.ToolCallRecords;
               break;
            case "--since" when at + 1 < options.Count && TimeOf(options[++at]) is {} time:
               since = time;
               break;
            case "--tool" when at + 1 < options.Count:
               tool = options[++at];
               break;
            default:
               return false;
         }
      }

      var records = file.Records().Where(it => (since is null || it.Time >= since) && (tool is null || it.Tool == tool)).ToList();
      Console.WriteLine($"{records.Count} tool calls recorded in {file.Folder}{(since is {} from ? $" since {from.LocalDateTime:yyyy-MM-dd HH:mm}" : "")}, "
                      + "in milliseconds. A step's median is of the calls that ran it.");
      if(records.Count == 0) return true;

      Console.WriteLine();
      foreach(var line in new ToolCallTimings(records).Table()) Console.WriteLine(line);
      return true;
   }

   /// <summary>
   ///   The time <paramref name="text"/> names: a while ago, such as <c>30m</c>, <c>2h</c> or <c>1d</c>, or a local time,
   ///   such as <c>10:00</c> or <c>2026-12-03T10:00</c>. Null when it names none.
   /// </summary>
   static DateTimeOffset? TimeOf(string text)
   {
      if(text.Length > 1 && double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
      {
         switch(text[^1])
         {
            case 'm': return DateTimeOffset.Now - TimeSpan.FromMinutes(amount);
            case 'h': return DateTimeOffset.Now - TimeSpan.FromHours(amount);
            case 'd': return DateTimeOffset.Now - TimeSpan.FromDays(amount);
         }
      }

      return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time) ? time : null;
   }
}
