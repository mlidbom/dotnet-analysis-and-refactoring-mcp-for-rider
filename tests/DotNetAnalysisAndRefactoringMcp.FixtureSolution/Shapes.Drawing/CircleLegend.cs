namespace Shapes.Drawing;

/// <summary>A legend whose values call each of LegendText's AppendFormatted overloads, though no code here names one.</summary>
public static class CircleLegend
{
  public static string For(double radius, bool filled) => Legend.Of($"circle of radius {radius}, {(filled ? 1 : "unfilled")}{null}");
}
