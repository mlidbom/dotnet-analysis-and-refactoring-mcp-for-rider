namespace Shapes.Drawing.Renaming;

public sealed record Scale(int Factor)
{
  public int Apply(int number) => Factor * number;
}
