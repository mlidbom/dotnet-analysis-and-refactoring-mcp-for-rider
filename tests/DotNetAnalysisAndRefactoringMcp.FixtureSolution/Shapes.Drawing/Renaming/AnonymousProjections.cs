namespace Shapes.Drawing.Renaming;

public static class AnonymousProjections
{
   public static int Total(int value)
   {
      var counts = new { Started = value, Finished = 1 };
      return counts.Started + counts.Started - counts.Finished;
   }

   public static IEnumerable<int> Double(int[] values)
   {
      var query = from value in values select new { Twice = value * 2 };
      return query.Where(it => it.Twice > 0).Select(it => it.Twice);
   }

   public static int Sum(int value)
   {
      var first = new { Amount = value };
      var second = new { Amount = 2 };
      var other = new { Amount = 1, Color = 2 };
      return new[] { first, second }.Sum(it => it.Amount) + first.Amount + second.Amount + other.Amount;
   }

   public static string Describe(FileInfo file)
   {
      var info = new { file.Name };
      return info.Name + info.Name;
   }

   public static long Size(FileInfo file)
   {
      var info = new { file.Length };
      return info.Length;
   }
}
