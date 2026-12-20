namespace Shapes.ParameterRenames;

public class PixelMap : IPixelMap
{
  public int Scale(int pixel) => pixel * 2;
  public int Reflect(int pixel) => -pixel;
  public int Crop(int pixel) => Math.Max(0, pixel);
  public int Translate(int pixel, int distance) => pixel + distance;
  public int Project(int pixel, int distance) => pixel * distance;

  public int Scale(int pixel, int factor) => pixel * factor;
}
