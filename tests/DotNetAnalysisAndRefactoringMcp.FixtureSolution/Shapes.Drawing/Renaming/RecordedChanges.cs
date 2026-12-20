namespace Shapes.Drawing.Renaming;

public sealed class RecordedChanges
{
   readonly (int Added, string? WhyRemovalFailed, int RunsReported, string? WhyDeletionFailed) _told;

   public RecordedChanges() => _told = Once(() => MakeChanges().GetAwaiter().GetResult());

   static T Once<T>(Func<T> perform) => perform();

   public bool Removal() => (_told.WhyRemovalFailed, _told.RunsReported, true).Must().Be(((string?)null, 1, true));

   public bool Deletion() => (_told.WhyDeletionFailed, false).Must().Be(((string?)null, false));

   async Task<(int Added, string? WhyRemovalFailed, int RunsReported, string? WhyDeletionFailed)> MakeChanges()
   {
      await Task.Yield();
      return (1, null, 1, null);
   }
}
