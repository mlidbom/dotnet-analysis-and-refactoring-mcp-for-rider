namespace Shapes;

/// <summary>A shape's legend, written as a <c>$"…"</c> that <see cref="LegendText"/> builds.</summary>
public static class Legend
{
  public static string Of(ref LegendText text) => text.Written();
}
