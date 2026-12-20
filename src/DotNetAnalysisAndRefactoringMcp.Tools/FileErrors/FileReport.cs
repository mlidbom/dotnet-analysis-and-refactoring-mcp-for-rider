using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;

namespace DotNetAnalysisAndRefactoringMcp.FileErrors;

/// <summary>
/// The diagnostics of one file, deduplicated as they arrive.
/// </summary>
sealed class FileReport
{
   readonly List<DiagnosticEntry> _entries = new List<DiagnosticEntry>();
   readonly Dictionary<(int, int), DiagnosticEntry> _unresolvedAt = new Dictionary<(int, int), DiagnosticEntry>();

   /// <summary>By the line, and where on it the attribute's value begins: the first name in it not resolved.</summary>
   readonly Dictionary<(int, int), DiagnosticEntry> _unresolvedInAttributeValue = new Dictionary<(int, int), DiagnosticEntry>();
   readonly Dictionary<string, int> _inspectionFailures = new Dictionary<string, int>();
   readonly HashSet<string> _missingGrants = new();
   string _failure;

   /// <summary>Whether the file is worth showing in changed mode: it has errors, or wasn't wholly checked.</summary>
   public bool Failed => Incomplete || Errors.Any();
   public bool Incomplete => _failure != null || _inspectionFailures.Count > 0;

   public IEnumerable<DiagnosticEntry> Errors => _entries.Where(x => x.Severity == "error");
   public IEnumerable<DiagnosticEntry> ErrorsAndCrefWarnings => _entries.Where(it => it.Severity == "error" || it.Cref != null);

   public static FileReport Failure(string message) => new FileReport { _failure = message };

   public void Add(ITreeNode node, string severity, string message)
   {
      var entry = Entry(node, severity, message);
      if(entry != null && !_entries.Any(x => x.Line == entry.Line && x.Column == entry.Column && x.Message == entry.Message))
         _entries.Add(entry);
   }

   public void AddInaccessible(ITreeNode node, string name, string note)
   {
      if(note != null) _missingGrants.Add(note);
      AddUnresolved(node, "error", $"Cannot access symbol '{name}'");
   }

   /// <remarks>
   /// <c>journey.Departing</c> starts where <c>journey</c> does, and the walk visits the outer node first.
   /// The later, inner entry at the same position is the root cause, so it replaces the earlier one.
   /// </remarks>
   public void AddUnresolved(ITreeNode node, string severity, string message)
   {
      var entry = Entry(node, severity, message);
      if(entry == null)
         return;

      if(_unresolvedAt.TryGetValue((entry.Line, entry.Column), out var outer))
         _entries.Remove(outer);

      _unresolvedAt[(entry.Line, entry.Column)] = entry;
      _entries.Add(entry);
   }

   /// <summary>
   ///   A name in a doc comment that ReSharper doesn't resolve, such as a cref's, as a warning: the compiler's
   ///   <c>CS1574</c> is one, given only where the documentation file is generated, and ReSharper fails on some crefs
   ///   that the compiler resolves (<see cref="CrefsReSharperDoesntResolve"/>). Of an attribute's value, such as
   ///   <c>Archive.MovingIn.Done</c>, only the first name it doesn't resolve, at that name: the names after it can't
   ///   resolve once it doesn't.
   /// </summary>
   /// <remarks>
   ///   Until 2026-12-11 each was an error at the start of its doc comment, which listed only the last of them: a check
   ///   of the changed files listed crefs of Cloyt's that its build resolves, as errors.
   /// </remarks>
   public void AddUnresolvedInADocComment(IReference reference, string name, bool ambiguous)
   {
      var range = reference.GetDocumentRange();
      if(!range.IsValid())
         return;

      var (line, column) = PsiHelpers.GetLineColumn(range.StartOffset);
      var lineText = PsiHelpers.LineText(range.Document, line);
      var attributeValue = (line, lineText.LastIndexOf("=\"", Math.Min(column - 1, lineText.Length - 1), StringComparison.Ordinal));
      if(_unresolvedInAttributeValue.TryGetValue(attributeValue, out var first))
      {
         if(first.Column <= column)
            return;
         _entries.Remove(first);
      }

      var knownMistake = CrefsReSharperDoesntResolve.IsToAnExtensionBlocksMember(name) ? $" ({CrefsReSharperDoesntResolve.ToAnExtensionBlocksMember})" : "";
      var entry = new DiagnosticEntry
                  {
                     Severity = "warning",
                     Cref = reference is IDocCRefElement or IDocCRefParameterTypeName ? ((ITreeNode)reference).GetText() : null,
                     Message = ambiguous ? $"Ambiguous cref '{name}'" : $"Cannot resolve symbol '{name}' in a doc comment{knownMistake}",
                     Line = line,
                     Column = column,
                     Offset = range.TextRange.StartOffset,
                     Text = lineText.Trim()
                  };
      _unresolvedInAttributeValue[attributeValue] = entry;
      _entries.Add(entry);
   }

   public void InspectionFailed(Exception exception)
   {
      var type = exception.GetType().Name;
      _inspectionFailures[type] = _inspectionFailures.TryGetValue(type, out var count) ? count + 1 : 1;
   }

   public string Render(string filePath, int max)
   {
      if(_failure != null)
         return $"{filePath} — error: {_failure}";

      var ordered = Ordered();
      var text = new StringBuilder();
      text.Append($"{filePath} — {ordered.Count} {(ordered.Count == 1 ? "diagnostic" : "diagnostics")}");
      if(ordered.Count > max)
         text.Append($" (showing {max}; raise maxDiagnostics to see more)");
      text.Append('\n');

      foreach(var note in _missingGrants) text.Append(note).Append('\n');
      foreach(var entry in ordered.Take(max))
         entry.AppendTo(text);

      AppendPartial(text);

      return text.ToString().TrimEnd();
   }

   public string RenderErrors(string filePath, ref int budget)
   {
      if(_failure != null)
         return $"=== {filePath} ===\nerror: {_failure}";

      var errors = Errors.OrderBy(x => x.Line).ThenBy(x => x.Column).ToList();
      var text = new StringBuilder($"=== {filePath} — {errors.Count} errors ===\n");
      var shown = Math.Max(0, Math.Min(budget, errors.Count));
      foreach(var note in _missingGrants) text.Append(note).Append('\n');
      foreach(var entry in errors.Take(shown))
         entry.AppendTo(text);

      if(shown < errors.Count)
         text.Append($"(+{errors.Count - shown} more; raise maxDiagnostics to see them)\n");

      budget -= shown;
      AppendPartial(text);

      return text.ToString().TrimEnd();
   }

   List<DiagnosticEntry> Ordered() =>
      _entries
        .OrderBy(x => x.Severity == "error" ? 0 : 1)
        .ThenBy(x => x.Line)
        .ThenBy(x => x.Column)
        .ToList();

   void AppendPartial(StringBuilder text)
   {
      if(_inspectionFailures.Count == 0)
         return;

      var count = _inspectionFailures.Values.Sum();
      var types = string.Join(", ", _inspectionFailures.Keys);
      text.Append($"\nReSharper could not inspect {count} nodes ({types}); results for this file are partial");
   }

   static DiagnosticEntry Entry(ITreeNode node, string severity, string message)
   {
      var range = TreeNodeExtensions.GetDocumentRange(node);
      if(!range.IsValid())
         return null;

      var (line, column) = PsiHelpers.GetLineColumn(range.StartOffset);

      return new DiagnosticEntry
             {
                Severity = severity,
                Message = message,
                Line = line,
                Column = column,
                Offset = range.TextRange.StartOffset,
                Text = PsiHelpers.TruncateSnippet(node.GetText(), 200)
             };
   }
}
