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
}
