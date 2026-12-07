namespace Shapes.Drawing.Moving;

/// <summary>
///   A generic type declared in two parts, this file and <c>Shelf.Slot.cs</c>, that the specifications move to another
///   namespace: its CLR name, <c>Shelf`1</c>, isn't its name.
/// </summary>
public sealed partial class Shelf<TItem>
{
  readonly List<Slot> _slots = [];

  public void Put(TItem item) => _slots.Add(new Slot(item));

  public int Count => _slots.Count;
}
