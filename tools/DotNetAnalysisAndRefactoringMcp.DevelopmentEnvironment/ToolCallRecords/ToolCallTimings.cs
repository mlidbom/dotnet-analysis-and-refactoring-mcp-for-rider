using System.Globalization;

namespace DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment.ToolCallRecords;

/// <summary>
///   How long tool calls took, per tool, from their <see cref="ToolCallRecord"/>s: how many there were, how many
///   answered with an error, the median and 90th percentile of their total time, and the median of each step's time.
///   A tool's batches of edits, and the edits of its batches, are shown apart from its other calls.
/// </summary>
public sealed class ToolCallTimings
{
   /// <summary>The steps in the order a call runs them: the tools' <c>ToolCallStep</c>.</summary>
   static readonly string[] StepsInTheirOrder = ["expand", "diskSync", "indexing", "moduleReferences", "work", "save", "fileMoves"];

   /// <summary>Wide enough for the longest heading, <c>fileMoves</c>, and the space before it.</summary>
   const int NumberWidth = 10;

   readonly IReadOnlyList<ToolCallRecord> _records;

   public ToolCallTimings(IReadOnlyList<ToolCallRecord> records) => _records = records;

   /// <summary>
   ///   The summary as a table, a line per tool, in milliseconds, with a column for each step that any of the calls ran.
   ///   A step's median is of the calls that ran it.
   /// </summary>
   public IReadOnlyList<string> Table()
   {
      var rows = _records.GroupBy(LabelOf).OrderBy(it => it.Key, StringComparer.Ordinal).Select(it => new Row(it.Key, [.. it])).ToList();
      var steps = StepsInTheirOrder.Concat(_records.SelectMany(it => it.Steps.Keys).Except(StepsInTheirOrder).Distinct().Order(StringComparer.Ordinal))
                                   .Where(step => _records.Any(it => it.Steps.ContainsKey(step)))
                                   .ToList();
      var labelWidth = rows.Select(it => it.Label.Length).Append("tool".Length).Max();

      return
      [
         $"{"tool".PadRight(labelWidth)}{Column("calls")}{Column("errors")}{Column("median")}{Column("p90")} |" + string.Concat(steps.Select(Column)),
         .. rows.Select(row => $"{row.Label.PadRight(labelWidth)}{Column(row.Count)}{Column(row.Errors)}{Column(row.MedianTotal)}{Column(row.Percentile90Total)} |"
                             + string.Concat(steps.Select(step => Column(row.MedianOf(step)))))
      ];
   }

   /// <summary>The tool, and for an edit of a batch or a batch of edits, which of them it is: the row it's counted in.</summary>
   static string LabelOf(ToolCallRecord record) =>
      record.IsAnEditOfABatch ? $"{record.Tool} (edit of a batch)"
      : record.IsABatchOfEdits ? $"{record.Tool} (batch of edits)"
      : record.Tool;

   static string Column(string heading) => heading.PadLeft(NumberWidth);
   static string Column(int count) => Column(count.ToString(CultureInfo.InvariantCulture));
   static string Column(double? milliseconds) => Column(milliseconds is {} known ? Math.Round(known).ToString(CultureInfo.InvariantCulture) : "-");

   /// <summary>The calls of one row of the table.</summary>
   sealed class Row(string label, IReadOnlyList<ToolCallRecord> calls)
   {
      public string Label { get; } = label;
      public int Count => calls.Count;
      public int Errors => calls.Count(it => it.Error);
      public double? MedianTotal => Percentile(calls.Select(it => it.TotalMs), 50);
      public double? Percentile90Total => Percentile(calls.Select(it => it.TotalMs), 90);

      /// <summary>The median time of <paramref name="step"/> of the calls that ran it; null when none did.</summary>
      public double? MedianOf(string step) => Percentile(calls.Where(it => it.Steps.ContainsKey(step)).Select(it => it.Steps[step]), 50);

      /// <summary>
      ///   The nearest-rank <paramref name="percent"/>th percentile of <paramref name="milliseconds"/>: the smallest that
      ///   at least that percent of them are at or below. Null when there are none.
      /// </summary>
      static double? Percentile(IEnumerable<double> milliseconds, int percent)
      {
         var sorted = milliseconds.Order().ToList();
         var rank = (percent * sorted.Count + 99) / 100;
         return sorted.Count == 0 ? null : sorted[rank - 1];
      }
   }
}
