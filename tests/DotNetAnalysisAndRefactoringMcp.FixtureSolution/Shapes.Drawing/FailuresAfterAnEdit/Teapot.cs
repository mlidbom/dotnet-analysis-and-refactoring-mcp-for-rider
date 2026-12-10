namespace Shapes.Drawing.FailuresAfterAnEdit;

/// <summary>Its method is renamed by an edit whose save fails, as the specification's call asks: Rider applies it all the same.</summary>
public static class Teapot
{
  public static int Pour() => 1;
}
