using Shapes.ParameterRenames;

namespace Shapes.Drawing.ParameterRenames;

public static class PixelCalls
{
  public static int Scale(IPixelMap map) => map.Scale(pixel: 1) + new PixelMap().Scale(pixel: 2) + new ScreenMap().Scale(point: 3);
  public static int Crop(IPixelMap map) => map.Crop(pixel: 1) + new PixelMap().Crop(pixel: 2);
}
