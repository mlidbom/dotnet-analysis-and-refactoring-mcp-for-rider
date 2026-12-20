namespace Shapes.Drawing.Renaming;

public static class PixelQueries
{
  public static IReadOnlyList<int> Recent(int[] keys, Dictionary<int, (int At, int Value)> pixels, int since) =>
    [.. from key in keys
        where pixels.ContainsKey(key)
        let timed = pixels[key]
        where timed.At >= since
        orderby timed.At
        select timed.Value + timed.Value + timed.At + timed.At];

  public static IEnumerable<int> Flatten(int[][] rows) =>
    from row in rows
    from cell in row
    where cell > 0
    select cell + row.Length;

  public static IEnumerable<int> Totals(int[] pixels) =>
    from pixel in pixels
    group pixel by pixel % 2 into parity
    where parity.Any()
    select parity.Sum();

  public static IEnumerable<int> Matches(int[] pixels, int[] keys) =>
    from pixel in pixels
    join candidate in keys on pixel equals candidate into matches
    where matches.Any()
    select matches.Count() + pixel;

  public static int Unrelated(int timed) => timed;

  public static IEnumerable<int> Past(int[] keys, Dictionary<int, (int At, int Value)> pixels) =>
    from key in keys
    let timed = pixels[key]
    select timed.At;

  public static IEnumerable<int> Intensities(int[] pixels) =>
    (from value in pixels
     let intensity = value * 2
     where intensity > 0
     select new { intensity }).Select(it => it.intensity);

  public static IReadOnlyList<string> Labels((string? Label, int X)[] points) =>
    [.. from point in points
        where point.Label is not null
        let label = point.Label!
        let x = point.X
        where x >= 0
        let width = label.Length
        orderby point.X
        select label + width + point.X + point.Label];

  public static ILookup<int, int> Positives(int[][] points) =>
    (from point in points
     let count = point.Length
     where count > 0
     from value in point
     let scaled = value * count
     where scaled > 0
     select (Key: point.Length, scaled)).ToLookup(it => it.Key, it => it.scaled);

  public static Dictionary<int, int> Sizes(string[] rows) =>
    (from index in Enumerable.Range(0, rows.Length)
     let text = rows[index]
     where text is not null
     select (Id: index, text.Length)).DistinctBy(it => it.Id).ToDictionary(it => it.Id, it => it.Length);
}
