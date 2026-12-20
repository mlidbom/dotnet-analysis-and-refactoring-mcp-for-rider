namespace Shapes.ParameterRenames;

public interface IPixelMap
{
  int Scale(int pixel);
  int Reflect(int pixel);
  int Crop(int pixel);
  int Translate(int pixel, int distance);
  int Project(int pixel, int distance);
}
