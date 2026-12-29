using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Simulation.Saving;

namespace Meitou.Simulation.Items;

/// <summary>
/// An item as text and back, for a system that keeps items outside every inventory (docs/modding.md "Stored items"): the keys a save writes of it, so
/// its quality, condition, maker and unmodelled keys are kept, and a container's contents. Engine API of the KenshiMO fork, not in the original.
/// </summary>
public static class ItemArchive
{
    /// <summary>
    /// An item's save keys and, for a container, those of what it holds.
    /// </summary>
    sealed record Box(SaveKeys Keys, List<Box>? Contents);

    static readonly JsonSerializerOptions Options = new()
    {
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        IgnoreReadOnlyProperties = false,
    };

    /// <summary>
    /// The item as text. Its stolen mark is not kept: a caller must refuse a stolen item or keep the mark itself.
    /// </summary>
    public static string Write(ItemInstance item) => JsonSerializer.Serialize(Pack(SaveClanItem.Of(SavedKit.FromItem(item))), Options);

    /// <summary>
    /// A new item from <see cref="Write"/>'s text; null when the game data lacks its record.
    /// </summary>
    public static ItemInstance? Read(string text, ItemFactory factory) =>
        JsonSerializer.Deserialize<Box>(text, Options) is { } box ? SavedKit.WithContents(Unpack(box).ToItem(), factory) : null;

    static Box Pack(SaveClanItem item) => new(SaveKeys.Of(item.Record), item.Contents?.ConvertAll(Pack));

    static SaveClanItem Unpack(Box box) => new()
    {
        Record = box.Keys.ToRecord(FcsRecordType.InventoryItemState, ""),
        Contents = box.Contents?.ConvertAll(Unpack),
    };
}
