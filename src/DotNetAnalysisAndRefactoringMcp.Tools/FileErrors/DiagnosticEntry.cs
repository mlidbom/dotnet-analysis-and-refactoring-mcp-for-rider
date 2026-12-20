using System.Text;

namespace DotNetAnalysisAndRefactoringMcp.FileErrors;

sealed class DiagnosticEntry
{
   public string Severity;
   public string Cref;
   public string Message;
   public int Line;
   public int Column;
   public int Offset;
   public string Text;

   /// <summary>A rename may replace a whole comment, including other crefs on the same line.</summary>
   public (string Message, string Text) ComparisonKey => (Message, Cref ?? Text);

   /// <summary>Its line, <c>  6:17 error: Cannot resolve symbol 'DrawingStencil'</c>, and the code it is about under it.</summary>
   public void AppendTo(StringBuilder text)
   {
      text.Append($"  {Line}:{Column} {Severity}: {Message}\n");
      if(Text != null)
         text.Append($"    {Text}\n");
   }
}
