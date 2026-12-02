namespace Shapes.Drawing.Almanacs;

/// <summary>A year's days, by its <see cref="Seasons.Season"/>s.</summary>
public sealed class Almanac
{
   public IReadOnlyList<Seasons.Season> Parts { get; } = [new Seasons.Season("Spring")];
}
