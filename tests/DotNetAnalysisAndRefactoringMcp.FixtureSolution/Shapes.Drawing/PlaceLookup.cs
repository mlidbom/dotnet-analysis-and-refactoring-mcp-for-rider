using Shapes.Drawing.Gazetteers;

namespace Shapes.Drawing;

/// <summary>Looks places up in a <see cref="Gazetteer"/>.</summary>
public static class PlaceLookup
{
   public static Gazetteer Open() => new();
}
