using Shapes.Drawing.Almanacs;
using Shapes.Drawing.Almanacs.Seasons;

namespace Shapes.Drawing;

/// <summary>Reads an <see cref="Almanac"/>, as code outside its namespace does.</summary>
public static class AlmanacReading
{
   public static Season FirstSeasonOf(Almanac almanac) => almanac.Parts[0];

   public static Shapes.Drawing.Almanacs.Almanac Qualified() => new();
}
