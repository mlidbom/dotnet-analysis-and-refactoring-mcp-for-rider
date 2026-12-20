namespace Shapes.Drawing.Renaming;

public static class PixelLambdas
{
  public static IEnumerable<int> Bright(int[] pixels) =>
    pixels.Where(it => it > 0).Select(pixel => pixel * 2);

  public static Dictionary<int, int> Brightness(int[] pixels) =>
    pixels.ToDictionary(it => it, value => value * 2);

  public static IEnumerable<int> Indexed(int[] pixels) =>
    pixels.Where(it => it > 0).Select((it, index) => it * index);

  public static Dictionary<int, int> Positions(int[] pixels) =>
    pixels.ToDictionary(p => p + 1, position => position * 2);
}
