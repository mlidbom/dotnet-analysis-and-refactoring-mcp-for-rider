namespace Shapes.Drawing.Renaming;

static class TupleAssertions
{
   internal static Assertion<T> Must<T>(this T value) => new(value);

   internal sealed class Assertion<T>(T value)
   {
      readonly T _value = value;
      public bool Be(T expected) => EqualityComparer<T>.Default.Equals(_value, expected);
   }
}
