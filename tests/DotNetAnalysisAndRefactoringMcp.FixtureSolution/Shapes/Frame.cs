namespace Shapes;

public abstract class Frame
{
   internal string Label() => GetType().Name;
   private protected string Caption() => Label();
   private protected T Show<T>(T value) => value;
}
