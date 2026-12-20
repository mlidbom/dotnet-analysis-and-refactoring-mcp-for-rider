namespace Shapes.Drawing.Renaming;

public static class Projections
{
   static readonly string[] Words = ["circle", "square"];

   static (int Count, string Text) First() => (Count: Words.Length, Text: Words[0]);
   public static int CountWords() => First().Count;

   static IReadOnlyList<(int Rank, string Word)> Rankings()
   {
      return Words.Select(it => (Rank: it.Length, Word: it)).ToList();
   }
   public static int Best() => Rankings()[0].Rank;

   static int Width((int Size, string Kind) shape) => shape.Size;
   public static int WidthOfSquare() => Width((Size: 1, Kind: "square"));

   public static int Literal()
   {
      var scores = Words.Select(it => (Score: it.Length, Text: it)).ToList();
      return scores.Sum(it => it.Score);
   }

   static IReadOnlyList<(string Name, bool IsWell, string WhatItFound)> Findings() =>
      [.. Words.Select(it => (Name: it, IsWell: it.Length > 0, WhatItFound: it.Trim()))];

   public static string FirstFinding() => Findings().First(it => it.IsWell).WhatItFound;

   public static int[] Filter()
   {
      var words = Words.Select(it => (Word: it, Project: it.Length))
                       .Where(it => it.Project > 2).OrderBy(it => it.Word);
      var others = Words.Select(it => (Word: it, Project: it.Length));
      return [.. words.Select(it => it.Project), .. others.Select(it => it.Project)];
   }

   public static string[] Materialize()
   {
      var pieces = Words.Select(it => (Piece: it, Length: it.Length, Text: it.Trim())).ToList();
      return Read();

      string[] Read() => pieces.Select(it => it.Piece).ToArray();
   }
}
