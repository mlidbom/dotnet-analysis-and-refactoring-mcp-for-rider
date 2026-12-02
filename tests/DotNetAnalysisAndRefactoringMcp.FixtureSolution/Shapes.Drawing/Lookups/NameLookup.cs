namespace Shapes.Drawing.Lookups;

/// <summary>Finds a name in a list by its index, as ClaudeTooling's AigentsToResume finds an aigent.</summary>
public static class NameLookup
{
   public static (bool Found, string? Name) Find(IReadOnlyList<string> names, int index) =>
      index < names.Count ? (true, names[index]) : (false, null);

   public static string NameOrNone(IReadOnlyList<string> names, int index)
   {
      var lookedUp = Find(names, index);
      return lookedUp.Found ? lookedUp.Name! : "none";
   }
}
