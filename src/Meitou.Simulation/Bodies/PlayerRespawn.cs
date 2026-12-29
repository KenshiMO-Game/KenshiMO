using System.Numerics;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace Meitou.Simulation.Bodies;

/// <summary>
/// An item a respawned character starts again with: worn when a slot of its takes it.
/// </summary>
public readonly record struct RespawnItem(string Record, int Quantity = 1, int Quality = 0);

/// <summary>
/// Brings a dead player character back elsewhere, leaving what it carried where it fell (docs/modding.md "Player respawn"). KenshiMO, not in the
/// original.
/// </summary>
public static class PlayerRespawn
{
    /// <summary>
    /// How far apart (world units) the items lie: the n-th at this times the root of n, turned by the golden angle.
    /// </summary>
    const float Spread = 4;

    /// <summary>
    /// Respawns the dead <paramref name="character"/> of a human faction standing at <paramref name="at"/>, healed (lost limbs stay lost) and with
    /// <paramref name="kit"/>. A carrier lets it go and a cage, pole or bed gives it up. What it carried and wore, its bag with its contents, lies
    /// where it fell as <see cref="GroundItem.Remains"/>; with <paramref name="keepWorn"/> its worn gear stays on and only the grids and the bag
    /// fall. Fitted limbs stay; locks put on it are gone. Returns where it fell and how many stacks lie there; null, changing nothing, when it is
    /// not a dead player character. From a system's <c>Inputs</c> or an operator step: later in the tick the place it moves to is overwritten.
    /// </summary>
    public static (Vector3 Fell, int Stacks)? Respawn(World world, CharacterId character, Vector3 at, bool keepWorn, IReadOnlyList<RespawnItem> kit)
    {
        var table = world.Characters;
        if (table.Phase != TablePhase.Inputs) throw new InvalidOperationException("PlayerRespawn.Respawn runs in the inputs phase only");
        if (world.SystemOf<PopulationSystem>() is not { } population) return null;
        if (!table.TryResolveNext(character, out int slot)) return null;
        if (table.Cold(slot) is not { IsPlayer: true, Medical.Dead: true } cold) return null;

        if (table.TryResolveNext(cold.CarriedBy, out int carrier)) world.SystemOf<CarrySystem>()?.LetGo(world, carrier);
        if (cold.IsImprisoned) world.Fixtures.ClearHold(world, character);
        else world.Fixtures.LeaveBed(world, character);

        var fell = table.Next[slot].Position;
        int stacks = cold.Inventory is { } inventory ? Leave(world, inventory, fell, keepWorn) : 0;

        DebugCheats.Resuscitate(world, population.Data, population.Assembly, new DebugResuscitate([character]) { Tick = world.Tick });
        // Also drops the body's ragdoll, which would stand it up where it fell.
        CharacterUnstuck.ApplyRelocation(world, slot, character, cold, at with { Y = world.Walkability.GroundHeight(at.X, at.Z, at.Y) });

        if (cold.Inventory is { } own) Equip(population.Data, own, cold, kit);
        population.Assembly.RefreshEquipment(cold);
        return (fell, stacks);
    }

    /// <summary>
    /// Lays the inventory's items on the ground around <paramref name="fell"/>; returns how many stacks.
    /// </summary>
    static int Leave(World world, Inventory inventory, Vector3 fell, bool keepWorn)
    {
        inventory.Items.RemoveAll(i => i.LockedOn);
        var left = inventory.Items.FindAll(i => !InventoryCommands.IsLimbSection(i.Section)
            && !(keepWorn && i.Section != "backpack_attach" && InventoryCommands.IsEquipmentSection(i.Section)));

        for (int n = 0; n < left.Count; n++)
        {
            inventory.Items.Remove(left[n]);
            var (sin, cos) = MathF.SinCos(n * 2.39996f);
            float r = Spread * MathF.Sqrt(n);
            world.GroundItems.Drop(left[n], fell + new Vector3(cos * r, 0, sin * r), n, null, remains: true);
        }

        return left.Count;
    }

    /// <summary>
    /// Gives the kit: worn where a slot takes it, else in the grids; a slot already filled, a weapon beside one it carries, or has no room for, is left out.
    /// </summary>
    static void Equip(PopulationData data, Inventory inventory, CharacterCold cold, IReadOnlyList<RespawnItem> kit)
    {
        foreach (var entry in kit)
        {
            if (data.Items.Create(entry.Record, entry.Quantity) is not { } item) continue;
            if (!DebugCheats.ApplyQuality(data, null, entry.Quality, item, out _)) continue;

            bool filled = inventory.Items.Exists(i => InventoryCommands.IsEquipmentSection(i.Section)
                && (i.Section == item.EquipmentSection || i.Type == item.Type && i.Type == Data.Fcs.FcsRecordType.Weapon));
            if (filled) continue;

            if (!InventoryCommands.TryEquip(inventory, item, cold)) inventory.Add(item);
        }
    }
}
