using Shapes.ParameterRenames;

namespace Shapes.Drawing.ParameterRenames;

public class ScreenMap : IPixelMap
{
  public int Scale(int point) => point * 3;
  public int Reflect(int point) => -point;
  public int Crop(int point) => Math.Max(0, point);
  public int Translate(int point, int offset) => point + offset;
  public int Project(int point, int offset) => point * offset + Same((point, point)).Item1;

  static T Same<T>(T value) => value;
}
