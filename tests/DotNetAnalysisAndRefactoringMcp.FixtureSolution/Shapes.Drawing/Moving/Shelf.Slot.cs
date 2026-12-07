namespace Shapes.Drawing.Moving;

public sealed partial class Shelf<TItem>
{
  /// <summary>One item put on the shelf.</summary>
  sealed class Slot(TItem item)
  {
    public TItem Item { get; } = item;
  }
}
