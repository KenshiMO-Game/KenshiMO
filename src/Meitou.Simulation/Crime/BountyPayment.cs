namespace Meitou.Simulation.Crime;

/// <summary>
/// A native bounty payment to the player. <see cref="PayingFaction"/> is the cage owner's faction or the desk speaker's
/// faction. <see cref="Amount"/> is the cats actually credited to the player, after any reduction for a dead target.
/// </summary>
public readonly record struct BountyPayment(long Tick, CharacterId Claimant, CharacterId Target, int PayingFaction, int Amount);

/// <summary>
/// A system asked before a native bounty payment to a player whether it is made (docs/modding.md "Bounty payments"). Asked serially, in system order,
/// until one refuses. A refused bounty stays unclaimed. It may read the world and must not change it. One that throws is disabled for this world and
/// its fault enters the state hash. Engine API, not in the original.
/// </summary>
public interface IBountyPaymentRule : ITickSystem
{
    /// <summary>
    /// Null to let <paramref name="payment"/> be made, else what the player reads instead.
    /// </summary>
    string? Refuse(World world, in BountyPayment payment);
}

/// <summary>
/// A system told once after the game pays a bounty at a desk or cage. Observers are called serially in system order.
/// They may read the world and update their own hashed state. Gameplay changes go through commands.
/// An observer that throws is disabled for this world and its fault enters the state hash.
/// </summary>
public interface IBountyPaymentObserver : ITickSystem
{
    /// <summary>
    /// The payment was credited and the bounty entry was marked claimed.
    /// </summary>
    void BountyPaid(World world, in BountyPayment payment);
}
