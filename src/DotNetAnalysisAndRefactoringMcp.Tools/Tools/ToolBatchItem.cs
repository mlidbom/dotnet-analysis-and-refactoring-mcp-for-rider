using System;
using JetBrains.Application;
using Newtonsoft.Json.Linq;

namespace DotNetAnalysisAndRefactoringMcp.Tools;

/// <summary>One input of a <see cref="ToolBatch"/> and the section of its answer that belongs to it.</summary>
sealed class ToolBatchItem(JObject arguments, string label, int number, int total)
{
   public JObject Arguments { get; } = arguments;
   public string Section(object answer) => $"=== [{number}/{total}] {label} ===\n{ToolText.Of(answer)}";

   /// <summary>A failure in this item gets an answer too, while the other items can still run.</summary>
   public object Isolated(Func<object> work)
   {
      try { return work(); }
      catch(Exception exception) when(exception is not OperationCanceledException)
      {
         Interruption.Current.CheckAndThrow();
         return new { error = ToolFailure.Logged(exception, label) };
      }
   }
}
