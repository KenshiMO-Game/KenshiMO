using System.Numerics;
using Meitou.Data.World;

namespace Meitou.Simulation.Replication.Hub;

/// <summary>
/// The camera leash on the server's side (docs/replication.md "Views", <b>Engine</b>): where the server forces it
/// (<see cref="ServerScaling.ForceCameraLeashFor"/>), what a client but an admin's says it looks at is put back near its own characters, whatever the
/// client's own leash did, so no client is sent a place none of its characters is near. Each loop frame, on the tick thread, before the send: a view
/// said once does not stay behind when the characters leave.
/// </summary>
sealed class SeatLeash
{
    /// <summary>
    /// How much farther than the client's own leash a view may be: a character is drawn a little behind where the server has it.
    /// </summary>
    const float Slack = 750;

    /// <summary>
    /// Where each player faction's characters are, by faction; the lists are kept and filled again every frame.
    /// </summary>
    readonly Dictionary<int, List<Vector3>> _anchors = [];

    /// <summary>
    /// Puts the views of <paramref name="clients"/> back within the leash.
    /// </summary>
    public void Hold(World world, IReadOnlyList<HubClient> clients)
    {
        if (clients.Count == 0 || world.Settings.Server?.ForceCameraLeashFor(world.Players.Mode) != true) return;

        Gather(world);
        foreach (var client in clients)
        {
            if (client.Phase == ClientPhase.Active && !client.IsAdmin && client.Seat is { } seat) Hold(client, seat);
        }
    }

    /// <summary>
    /// One client's view, the one it has before it says any, and the centre of its highlights. While its faction has no character, the last view
    /// that was allowed stays.
    /// </summary>
    void Hold(HubClient client, Player.PlayerSeat seat)
    {
        if (!_anchors.TryGetValue(seat.Faction.Index, out var anchors) || anchors.Count == 0)
        {
            if (seat.ViewPosition != client.HeldView) seat.ViewPosition = client.HeldView;
            seat.HighlightCentre = null;
            return;
        }

        if (seat.ViewPosition is { } view && Pulled(view, anchors) is { } back) seat.ViewPosition = back;
        if (client.FallbackView is { } first && Pulled(first, anchors) is { } near) client.FallbackView = near;
        if (seat.HighlightCentre is { } centre && Pulled(centre, anchors) is not null) seat.HighlightCentre = null;

        client.HeldView = seat.ViewPosition;
    }

    /// <summary>
    /// <paramref name="point"/> put back on the leash round the nearest of <paramref name="anchors"/>, or null when it is within it.
    /// </summary>
    static Vector3? Pulled(Vector3 point, List<Vector3> anchors) => KenshiCamera.Leashed(point, anchors, KenshiCamera.LeashRadius + Slack);

    /// <summary>
    /// Notes where every player faction's characters are, the dead with them: a player looks at their body until they return.
    /// </summary>
    void Gather(World world)
    {
        foreach (var held in _anchors.Values) held.Clear();

        var table = world.Characters;
        foreach (int slot in table.Slots(ColdColumn.Player))
        {
            if (table.Cold(slot) is not { IsPlayer: true, Departed: false } c) continue;

            if (!_anchors.TryGetValue(c.Faction, out var anchors)) _anchors[c.Faction] = anchors = [];
            anchors.Add(world.DrawnPositionOf(slot));
        }
    }
}
