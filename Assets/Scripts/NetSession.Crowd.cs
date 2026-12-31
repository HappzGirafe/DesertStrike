using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Matches of more than <see cref="BigTeam"/> players in a team, since 1.22.18 (an admin's match without the player limit:
/// <see cref="GameManager.PlayerLimitOff"/>). A snapshot of them all would be too much to send thirty, or even fifteen, times a
/// second, so there the snapshot tells of the match, the bomb and the guns on the ground, and only names the numbers of
/// everyone in it. The players themselves come in packets of their own (Msg.Crowd), each complete in itself: every time the
/// guest's own player, the people and whoever is nearest to the guest, and the others in turn, as many as fit into
/// <see cref="CrowdBytes"/>. However many there are, a guest gets about as much as in a match of 99 against 99.
///
/// Older games do not know these packets, so they are not let in (<see cref="TooOldFor"/>).
/// </summary>
public partial class NetSession
{
    /// <summary>The biggest team that is sent the way 1.22.17 knows.</summary>
    public const int BigTeam = 99;
    const byte InPacketsOfTheirOwn = 255;    // where a snapshot says how many players follow (never so many there before)
    const int CrowdBytes = 13000;            // for each guest, SnapshotEvery
    const int CrowdPacket = 1200;
    const int Nearest = 110;                 // about half of what fits

    bool CrowdMatch => gm.TeamSize > BigTeam;

    ushort crowdNumber;                      // host: of the packets sent together
    int crowdNumberIn = -1;                  // client: of the newest ones that came (-1: none in this match)
    readonly HashSet<int> crowdIn = new HashSet<int>();                                // client: everyone in the match
    readonly List<int> numbersOut = new List<int>();
    readonly List<(float Near, Combatant Who)> byDistance = new List<(float, Combatant)>();
    readonly HashSet<Combatant> sentNow = new HashSet<Combatant>();

    class NearestFirst : IComparer<(float Near, Combatant Who)>
    {
        public static readonly NearestFirst Order = new NearestFirst();
        public int Compare((float Near, Combatant Who) a, (float Near, Combatant Who) b) => a.Near.CompareTo(b.Near);
    }

    // Client, at a match's start and end.
    void ForgetCrowd()
    {
        crowdNumberIn = -1;
        crowdIn.Clear();
    }

    // In the snapshot, instead of the players: the numbers of them all, as runs that follow each other without a gap.
    void WriteNumbers(BinaryWriter w)
    {
        w.Write(InPacketsOfTheirOwn);
        numbersOut.Clear();
        foreach (var c in gm.Combatants) numbersOut.Add(c.NetId);
        numbersOut.Sort();
        var runs = new List<(int First, int Count)>();
        foreach (int number in numbersOut)
        {
            if (runs.Count > 0 && runs[runs.Count - 1].First + runs[runs.Count - 1].Count == number)
                runs[runs.Count - 1] = (runs[runs.Count - 1].First, runs[runs.Count - 1].Count + 1);
            else runs.Add((number, 1));
        }
        w.Write((ushort)runs.Count);
        foreach (var (first, count) in runs)
        {
            w.Write((ushort)first);
            w.Write((ushort)count);
        }
    }

    void ReadNumbers(BinaryReader r)
    {
        crowdIn.Clear();
        int runs = r.ReadUInt16();
        for (int i = 0; i < runs; i++)
        {
            int first = r.ReadUInt16(), count = r.ReadUInt16();
            for (int n = 0; n < count; n++) crowdIn.Add(first + n);
        }
    }

    // Host, with every snapshot of such a match.
    void SendCrowd()
    {
        crowdNumber++;
        foreach (var peer in Peers)
            if (!peer.Away) SendCrowd(peer);
    }

    void SendCrowd(Peer peer)
    {
        var all = gm.Combatants;
        var me = peer.Player != null ? peer.Player.Self : null;
        // Who watches, or lies dead and follows someone, sees another part of the map: those nearest change then too slowly to
        // matter, for everyone else comes in turn all the time.
        Vector3 here = me != null ? me.transform.position : gm.Map.SitePoint(true);
        byDistance.Clear();
        foreach (var c in all)
            byDistance.Add((c == me ? -2f : c.IsHuman ? -1f : (c.transform.position - here).sqrMagnitude, c));
        byDistance.Sort(NearestFirst.Order);

        sentNow.Clear();
        int left = CrowdBytes;
        var some = new MemoryStream();
        var writer = new BinaryWriter(some);
        var skins = new SkinTable();
        int count = 0;
        void Add(Combatant c)
        {
            if (!sentNow.Add(c)) return;
            WriteCombatant(writer, c, skins);
            count++;
            if (some.Length < CrowdPacket - 90 - skins.Bytes && count < 250) return;   // room for one more (a long name, three new skins)
            Finish();
        }
        void Finish()
        {
            if (count == 0) return;
            writer.Flush();
            byte[] players = some.ToArray();
            byte[] packet = Packet(w =>
            {
                w.Write((byte)Msg.Crowd);
                w.Write(crowdNumber);
                skins.Write(w);
                w.Write((byte)count);
                w.Write(players);
            });
            Send(packet, peer.EndPoint);
            left -= packet.Length;
            some.SetLength(0);
            skins = new SkinTable();
            count = 0;
        }

        for (int i = 0; i < byDistance.Count && (i < Nearest || byDistance[i].Near < 0f) && left > 0; i++) Add(byDistance[i].Who);
        for (int i = 0; i < all.Count && left > 0; i++)
        {
            peer.CrowdTurn = (peer.CrowdTurn + 1) % all.Count;
            Add(all[peer.CrowdTurn]);
        }
        Finish();
    }

    // Client. Ones older than the newest that came are skipped: their players have moved on (or come again soon).
    void ReadCrowd(BinaryReader r)
    {
        if (!gm.IsClient || crowdIn.Count == 0) return;   // the match's own snapshot comes first
        ushort number = r.ReadUInt16();
        if (crowdNumberIn >= 0 && (short)(number - crowdNumberIn) < 0) return;
        crowdNumberIn = number;
        var skins = SkinTable.Read(r);
        int count = r.ReadByte();
        for (int i = 0; i < count; i++)
        {
            var state = ReadCombatant(r, skins);
            if (crowdIn.Contains(state.NetId)) gm.ApplyNetCombatant(state, MyNetId);
        }
    }
}
