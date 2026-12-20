namespace Shapes.Drawing.Renaming;

/// <summary>
///   Readings passed as tuples to a generic method, whose type argument C# infers from them, with elements that C# names
///   after the field they read: the specifications rename <see cref="Freezing"/> for real.
/// </summary>
public static class Thermometer
{
   public const int Freezing = 0;
   public const int Boiling = 100;

   public static T Same<T>(T reading) => reading;

   public static (int, int) FreezingTwice() => Same((Freezing, Freezing));

   public static (int, int) FreezingAfterAWrittenName() => Same((Freezing: Boiling, Freezing));

   public static int FreezingReadByItsName() => Same((Freezing, Boiling)).Freezing;

   public static (int Low, int High)[] Array() => new (int Low, int High)[] { (Freezing, Boiling) };
   public static List<(int Low, int High)> Collection() => [(Freezing, Boiling)];
   public static readonly (int Low, int High) Range = (Freezing, Boiling);
   public static int Difference((int Low, int High) limits) => limits.High - limits.Low;
   public static int Span() => Difference((Freezing, Boiling));
   public static (int Low, int High) Limits() => (Freezing, Boiling);
   public static (int, int)[] EitherOrder() => new[] { (Freezing, Boiling), (Boiling, Freezing) };
   public static (int, int)[] EitherLimit(bool cold) => new[] { cold ? (Freezing, 1) : (Boiling, 2) };

   public static bool Compared() => (Freezing, Boiling).Must().Be((0, 100));

   public static int ByPosition()
   {
      var reading = (Freezing, Boiling);
      return reading.Item1;
   }

   public static int ByLabel()
   {
      var reading = (Freezing, Boiling);
      var other = (Freezing, 100);
      return reading.Freezing + other.Item1;
   }

   public static bool ExplicitLabel() => (Freezing: Freezing, Boiling).Must().Be((0, 100));
}
