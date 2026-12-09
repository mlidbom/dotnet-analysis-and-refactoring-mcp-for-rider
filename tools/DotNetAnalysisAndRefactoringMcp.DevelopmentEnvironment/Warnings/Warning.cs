using System.Text.RegularExpressions;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.Warnings;

/// <summary>
///   A warning of a build: its <see cref="Rule"/>, such as <c>CA2000</c>, the <see cref="Sproj"/> it is in, by its sname,
///   and its <see cref="Line"/> as MSBuild writes a warning:
///   <c>&lt;where&gt;: warning &lt;rule&gt;: &lt;message&gt; [&lt;project file&gt;]</c>.
/// </summary>
public sealed partial record Warning(string Rule, string Sproj, string Line)
{
   /// <summary>The warning that <paramref name="line"/> tells, as MSBuild writes one.</summary>
   public static Warning FromTheLine(string line)
   {
      var rule = RuleOfALine().Match(line) is { Success: true } ruleMatch ? ruleMatch.Groups["rule"].Value : "";
      var sproj = ProjectFileOfALine().Match(line) is { Success: true } projectMatch ? Path.GetFileNameWithoutExtension(projectMatch.Groups["project"].Value) : "";
      return new Warning(rule.Length > 0 ? rule : "(no rule)", sproj, line);
   }

   [GeneratedRegex(@": warning (?<rule>[^:\s]*)\s*:")]
   private static partial Regex RuleOfALine();

   [GeneratedRegex(@"\[(?<project>[^\]]+?\.\w+proj)(::[^\]]*)?\]\s*$")]
   private static partial Regex ProjectFileOfALine();
}
