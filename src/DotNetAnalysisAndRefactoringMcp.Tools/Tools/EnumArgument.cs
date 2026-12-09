#nullable enable
using System;
using System.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>
///   An argument whose value is one of a few words the tool lists, as a JSON schema's <c>enum</c> does, such as
///   <c>get_call_hierarchy</c>'s <c>direction</c>, <c>incoming</c> or <c>outgoing</c>. Agents write such a word in any
///   case, such as <c>Incoming</c>, and the tool takes it as the word it lists.
/// </summary>
public static class EnumArgument
{
   /// <summary>
   ///   The one of <paramref name="words"/> that <paramref name="given"/> is, its case and the white space around it
   ///   aside; null when it is none of them, or not given.
   /// </summary>
   public static string? ValueOf(string? given, params string[] words) =>
      given == null ? null : words.FirstOrDefault(word => word.Equals(given.Trim(), StringComparison.OrdinalIgnoreCase));
}
