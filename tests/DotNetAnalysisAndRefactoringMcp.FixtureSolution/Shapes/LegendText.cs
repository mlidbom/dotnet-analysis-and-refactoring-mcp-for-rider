using System.Runtime.CompilerServices;
using System.Text;

namespace Shapes;

/// <summary>
///   What the compiler turns a <c>$"…"</c> passed to <see cref="Legend.Of"/> into: this constructor, then an
///   <see cref="AppendLiteral"/> for each piece of text and an AppendFormatted for each value, none of which code names.
/// </summary>
[InterpolatedStringHandler]
public ref struct LegendText
{
  readonly StringBuilder _text;

  public LegendText(int literalLength, int formattedCount) => _text = new StringBuilder(literalLength + formattedCount);

  public void AppendLiteral(string value) => _text.Append(value);

  public void AppendFormatted<T>(T value) => _text.Append(value);

  /// <summary>For a value whose type the compiler can't infer: <c>{null}</c>, or a conditional of an int and a string.</summary>
  public void AppendFormatted(object? value) => _text.Append(value);

  public string Written() => _text.ToString();
}
