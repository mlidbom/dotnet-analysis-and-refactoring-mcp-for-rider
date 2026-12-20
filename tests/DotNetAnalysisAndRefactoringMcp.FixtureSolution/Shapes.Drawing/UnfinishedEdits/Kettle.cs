namespace Shapes.Drawing.UnfinishedEdits;

/// <summary>A cancelled edit must leave <see cref="Boil"/> unchanged even after Rider's main thread becomes free.</summary>
public sealed class Kettle
{
  public int Boil() => 100;
}
