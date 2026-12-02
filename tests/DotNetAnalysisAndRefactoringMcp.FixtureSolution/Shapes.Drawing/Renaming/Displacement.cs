namespace Shapes.Drawing.Renaming;

public static class Displacement
{
  public static int Between(int start, int end) => end - start;
  public static int Zero => Between(0, 0);
  public static (int X, int Y) Origin() => (0, 0);
}
