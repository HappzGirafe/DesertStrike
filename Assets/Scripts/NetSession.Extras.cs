using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// What 1.22.11 added to network games (grenades, and the game modes: <see cref="GameMode"/>), with no new protocol
/// version, so older games still play with these:
/// - a client's Hello ends with a byte that says its game knows them. Older hosts ignore it.
/// - every snapshot ends with a byte: the mode, and whether grenades are in play. Older games stop reading before it.
/// - the host sends the rest in a message of its own, Msg.Extras, as it changes (ten times a second at most, at once for a
///   throw) and every second: who has which grenades, and the ones in the air, smoking and burning.
/// A player whose game is older would not see smoke or fire, so grenades are only in play while everyone's game knows them
/// (<see cref="EveryoneKnowsExtras"/>, checked as a round starts), and only those games can join a Deathmatch or hide and
/// seek (<see cref="TooOldFor"/>).
///
/// 1.22.12 brought one more grenade, the plain one (GrenadeKind.Frag), in bits that 1.22.11 does not look at. That game says 2
/// at the end of its Hello; with a 1.22.11 game in the match only that grenade stays away (<see cref="EveryoneKnowsFrags"/>).
/// 1.22.14 says 3: it knows that whoever hides in hide and seek is half as big (<see cref="EveryoneKnowsSmallHiders"/>).
/// 1.22.15 says 4: its Street is the one the owner finished in Blender.
/// 1.22.17 says 5: it puts packets together that come in pieces (NetSession.Parts.cs), as those of a match with more than ten
/// players in a team do.
/// 1.22.18 says 6: it knows the packets of a match with more than 99 players in a team (NetSession.Crowd.cs), and its Street is
/// twice as big. Older games have other walls there, so on Street both the host and everyone who joins need 1.22.18
/// (<see cref="TooOldFor"/>, <see cref="OlderStreet"/>).
/// </summary>
public partial class NetSession
{
    const byte ExtrasLevel = 6;              // at the end of Hello: 1 grenades and modes (1.22.11), 2 the plain grenade too (1.22.12), 3 small hiders (1.22.14), 4 the owner's Street (1.22.15), 5 packets in pieces (1.22.17), 6 any number of players and the bigger Street (1.22.18)
    const byte ExtrasFormat = 1;             // a later layout of Msg.Extras gets 2: a game skips formats it does not know
    const float ExtrasInterval = 0.1f, ExtrasResend = 1f;

    /// <summary>-ds-no-extras-net: this game acts like one from before 1.22.11 on the network (tests of old and new games
    /// together).</summary>
    static readonly bool NoExtrasNet = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-no-extras-net") >= 0;

    byte[] lastExtras;                       // host: the last one sent (without its sequence number)
    ushort extrasSequence;
    float nextExtras, nextExtrasResend;
    int extrasSequenceIn = -1;               // client: the last one taken (-1: take the next one, whatever it is)

    /// <summary>Host (or a match on this PC only): everyone who plays can see grenades and the modes.</summary>
    public bool EveryoneKnowsExtras => !NoExtrasNet && OlderPlayer == null;

    /// <summary>Host: a player whose game is older than 1.22.11, or null.</summary>
    public string OlderPlayer
    {
        get
        {
            foreach (var peer in Peers)
                if (!peer.Spectator && !peer.Away && !peer.KnowsExtras) return peer.Name;
            return null;
        }
    }

    /// <summary>Host (or a match on this PC only): everyone who plays has a game with the plain grenade.</summary>
    public bool EveryoneKnowsFrags => EveryoneKnowsExtras && !Peers.Exists(p => !p.Spectator && !p.Away && p.Extras < 2);

    /// <summary>Host (or a match on this PC only): everyone who plays has a game that shows small hiders.</summary>
    public bool EveryoneKnowsSmallHiders => EveryoneKnowsExtras && !Peers.Exists(p => !p.Spectator && !p.Away && p.Extras < 3);

    void StopExtras()
    {
        lastExtras = null;
        nextExtras = nextExtrasResend = 0f;
        extrasSequenceIn = -1;
    }

    // Client, at a match's start and end: the next one is taken whatever its number.
    void ForgetExtras() => extrasSequenceIn = -1;

    // The snapshot's last two bytes. The first: 1 always, 2 grenades are in play, 4 and 8 the mode, 16 the others are hiding
    // from the seeker, 32 the plain grenade is in play too (1.22.12), 64 whoever hides is half as big (1.22.14), 128 the host's
    // Street is the owner's (1.22.15). The second, since 1.22.18 (games before that stop reading before it): 1 the host's
    // Street is the bigger one.
    void WriteMode(BinaryWriter w)
    {
        if (NoExtrasNet) return;
        w.Write((byte)(1 | (gm.GrenadesOn ? 2 : 0) | ((int)gm.Mode << 2) | (gm.Hiding ? 16 : 0) | (gm.InPlay(WeaponData.Frag) ? 32 : 0) | (gm.SmallHiders ? 64 : 0) | 128));
        w.Write((byte)1);
    }

    // Both bytes, the second one from 256 on; what an older host does not send is 0.
    static int ReadMode(BinaryReader r)
    {
        if (NoExtrasNet) return 0;
        var stream = r.BaseStream;
        int mode = stream.Position < stream.Length ? r.ReadByte() : 0;
        return stream.Position < stream.Length ? mode | r.ReadByte() << 8 : mode;
    }

    void ApplyMode(int mode) => gm.ApplyNetMode(mode != 0, (mode & 2) != 0, (mode & 32) != 0, (GameMode)Mathf.Min(mode >> 2 & 3, 2), (mode & 16) != 0, (mode & 64) != 0);

    /// <summary>Why a game that says this at the end of its Hello cannot play here (it shows the text), or null: it does not
    /// know the mode, or has the older Street.</summary>
    string TooOldFor(int extras) => Edition.Named(
        extras < 1 && gm.Mode != GameMode.Bomb ? $"This game plays {GameManager.ModeNames[(int)gm.Mode]}: it needs Low Strike 1.22.11 or newer."
        : extras < 6 && gm.Map.Id == Street ? $"This game is on {gm.Map.Name}: it needs Low Strike 1.22.18 or newer."
        : extras < 5 && gm.TeamSize > GameManager.MaxPerTeam && !CrowdMatch ? $"This game has teams of {gm.TeamSize}: it needs Low Strike 1.22.17 or newer."
        : extras < 6 && CrowdMatch ? $"This game has teams of {gm.TeamSize}: it needs Low Strike 1.22.18 or newer."
        : null);

    const string Street = "street";

    /// <summary>Client: a host older than 1.22.18 plays on Street, where its walls are others than this game's.</summary>
    static bool OlderStreet(string mapId, int mode) => mapId == Street && (mode & 256) == 0;

    /// <summary>Host, as a match starts: players whose games do not know its mode or its map are sent away.</summary>
    public void SendAwayOlderGames()
    {
        foreach (var peer in Peers.ToArray())
            if (TooOldFor(peer.Extras) is string reason) Kick(peer, reason);
    }

    void SendExtrasIfDue()
    {
        float now = Time.unscaledTime;
        if (NoExtrasNet || now < nextExtras && !gm.Grenades.News) return;
        nextExtras = now + ExtrasInterval;
        gm.Grenades.News = false;
        if (!Peers.Exists(p => !p.Away && p.KnowsExtras)) return;
        byte[] body = Packet(WriteExtras);
        if (lastExtras != null && now < nextExtrasResend && SameBytes(body, lastExtras)) return;
        lastExtras = body;
        nextExtrasResend = now + ExtrasResend;
        extrasSequence++;
        byte[] packet = Packet(w =>
        {
            w.Write((byte)Msg.Extras);
            w.Write(ExtrasFormat);
            w.Write(extrasSequence);
            w.Write(body);
        });
        foreach (var peer in Peers)
            if (!peer.Away && peer.KnowsExtras) Send(packet, peer.EndPoint);
    }

    // Under 1000 bytes: 4 for each player with grenades, and the thrown ones.
    void WriteExtras(BinaryWriter w)
    {
        var carrying = gm.Combatants.FindAll(c => c != null && (c.GrenadesCarried > 0 || c.HeldGrenade != GrenadeKind.None));
        if (carrying.Count > 40) carrying.Sort((a, b) => b.IsHuman.CompareTo(a.IsHuman));   // people first: they want to see their own
        w.Write((byte)Mathf.Min(carrying.Count, 40));
        for (int i = 0; i < carrying.Count && i < 40; i++)
        {
            var c = carrying[i];
            int counts = 0;
            for (int kind = 1; kind <= 4; kind++) counts |= Mathf.Clamp(c.GrenadeCount((GrenadeKind)kind), 0, 3) << (2 * (kind - 1));
            // The last byte: which of those four is in the hands, 8 and 16 how many plain ones there are, 32 one of them is in
            // the hands. 1.22.11 reads only the lowest three bits, and knows nothing past the fourth kind.
            bool frag = c.HeldGrenade == GrenadeKind.Frag;
            w.Write((ushort)c.NetId);
            w.Write((byte)counts);
            w.Write((byte)((frag ? 32 : (int)c.HeldGrenade) | Mathf.Clamp(c.GrenadeCount(GrenadeKind.Frag), 0, 3) << 3));
        }
        gm.Grenades.Write(w);
    }

    // Client. An older or repeated one (by its sequence number) is skipped, and one from before the match's first snapshot.
    void ReadExtras(BinaryReader r)
    {
        if (r.ReadByte() != ExtrasFormat || !gm.IsClient) return;
        ushort sequence = r.ReadUInt16();
        if (extrasSequenceIn >= 0 && (short)(sequence - extrasSequenceIn) <= 0) return;
        int count = r.ReadByte();
        var carried = new Dictionary<int, (int Counts, GrenadeKind Held)>();
        for (int i = 0; i < count; i++)
        {
            int netId = r.ReadUInt16();
            int counts = r.ReadByte(), more = r.ReadByte();
            carried[netId] = (counts | (more >> 3 & 3) << 8, (more & 32) != 0 ? GrenadeKind.Frag : (GrenadeKind)Mathf.Min(more & 7, 4));
        }
        extrasSequenceIn = sequence;
        foreach (var c in gm.Combatants)
        {
            carried.TryGetValue(c.NetId, out var has);
            c.ApplyNetGrenades(has.Counts, has.Held);
        }
        gm.Grenades.Read(r);
    }
}
