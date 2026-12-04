namespace Shapes.Drawing.Growing;

/// <summary>Circles grown and measured through the members of <see cref="ShapeExtensions"/>' extension block.</summary>
public static class Enlargements
{
  public static Circle WithAMargin(Circle circle) => circle.Grown(1);

  public static double WidthOf(Circle circle) => circle.Diameter;
}
