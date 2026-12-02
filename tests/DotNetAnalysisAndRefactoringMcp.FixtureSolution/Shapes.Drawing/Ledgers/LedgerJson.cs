using System.Text.Json.Serialization;

namespace Shapes.Drawing.Ledgers;

/// <summary>
/// How a ledger's header is written as JSON, generated at compile time, with the <see cref="KindOfLedger"/> by its name, as
/// ClaudeTooling's session host writes its frames.
/// </summary>
[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(LedgerHeader))]
partial class LedgerJson : JsonSerializerContext;
