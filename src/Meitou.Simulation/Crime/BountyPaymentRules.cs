namespace Meitou.Simulation.Crime;

/// <summary>
/// The world's systems that may refuse a bounty payment (<see cref="IBountyPaymentRule"/>).
/// </summary>
sealed class BountyPaymentRules : IHookHolder
{
    /// <summary>
    /// The registered rules, each disabled for this world once it fails.
    /// </summary>
    readonly SerialHooks<IBountyPaymentRule> _hooks = new(0x42505255, "bounty payment rule");

    /// <summary>
    /// Registers <paramref name="system"/> when it is a rule.
    /// </summary>
    public void Register(ITickSystem system, int systemIndex) => _hooks.Register(system, systemIndex);

    /// <summary>
    /// Whether a rule refuses the payment; <paramref name="claimer"/> is told why.
    /// </summary>
    internal bool Refused(World world, Player.PlayerFaction claimer, in BountyPayment payment)
    {
        if (!_hooks.Active || payment.Amount <= 0) return false;

        for (int i = 0; i < _hooks.Count; i++)
        {
            if (!_hooks.Enabled(i)) continue;

            try
            {
                if (_hooks[i].Refuse(world, payment) is not { } why) continue;

                world.Post(claimer, why);
                return true;
            }
            catch (Exception e)
            {
                _hooks.Threw(i, e);
            }
        }

        return false;
    }

    /// <summary>
    /// Adds the disabled rules to the world's state hash.
    /// </summary>
    public void HashFaults(ref StateHasher hash) => _hooks.HashFaults(ref hash);
}
