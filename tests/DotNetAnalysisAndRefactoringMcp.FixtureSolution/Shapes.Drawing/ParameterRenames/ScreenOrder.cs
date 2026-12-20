using Shapes.ParameterRenames;

namespace Shapes.Drawing.ParameterRenames;

public class ScreenOrder : PixelOrder
{
  public override int Compare(int x, int y) => x.CompareTo(y);
}
