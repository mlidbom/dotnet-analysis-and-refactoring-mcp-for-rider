namespace Shapes.Drawing.Ledgers;

/// <summary>What can happen to a ledger, nested by how the events relate, as in ClaudeTooling's tevents.</summary>
public interface ILedgerEvent
{
   /// <summary>The ledger's data: each event here is the whole new value of one of its properties.</summary>
   public static class PropertyUpdated
   {
      /// <summary>Who keeps the ledger.</summary>
      public interface Owner : ILedgerEvent { string Owner { get; } }
   }

   /// <summary>The ledger was opened, by its owner.</summary>
   public interface Opened : ILedgerEvent, PropertyUpdated.Owner
   {
      /// <summary>Its owner opened it, with an entry of its own as its first (<see cref="InItsThread.ByTheOwner"/>).</summary>
      public interface ByTheOwner : Opened;
   }

   /// <summary>An entry was written in the ledger: by whom is the type, such as <see cref="ILedgerEvent.InItsThread.ByTheOwner"/>.</summary>
   public interface InItsThread : ILedgerEvent
   {
      /// <summary>Its owner wrote it.</summary>
      public interface ByTheOwner : InItsThread;
   }
}
