using Meitou.Data.Fcs;
using Meitou.Simulation.Items;

namespace Meitou.Tests.Simulation;

/// <summary>
/// Items kept as text outside every inventory (docs/modding.md "Stored items").
/// </summary>
public class ItemArchiveTests
{
    /// <summary>
    /// Every item of the synthetic town comes back as it was, twice over.
    /// </summary>
    [Fact]
    public void An_item_comes_back_as_it_was()
    {
        var db = SyntheticTown.Database(anatomy: true, items: true);
        var factory = SyntheticTown.Data(db).Items;
        int seen = 0;
        foreach (var (id, _) in db.Records.Where(r => r.Value.Type is FcsRecordType.Item or FcsRecordType.Weapon or FcsRecordType.Armour or FcsRecordType.Container))
        {
            if (factory.Create(id, 3, 0.4f) is not { } item) continue;

            item.Charges = 0.25f;
            item.Level = 35;
            item.Crafter = "Ñu \"x\"";
            string text = ItemArchive.Write(item);
            var back = ItemArchive.Read(text, factory)!;
            Assert.Equal((item.Record, item.Quantity, item.Quality, item.Charges, item.Level, item.Crafter, item.MaterialId, item.CompanyId),
                (back.Record, back.Quantity, back.Quality, back.Charges, back.Level, back.Crafter, back.MaterialId, back.CompanyId));
            Assert.Equal(text, ItemArchive.Write(back));
            seen++;
        }

        Assert.True(seen > 0);
    }

    /// <summary>
    /// A record the game data lacks gives no item.
    /// </summary>
    [Fact]
    public void An_unknown_record_gives_nothing()
    {
        var factory = SyntheticTown.Data(SyntheticTown.Database(anatomy: true, items: true)).Items;
        Assert.Null(ItemArchive.Read("""{ "Keys": { "Strings": { "base data sid": "none" } } }""", factory));
    }
}
