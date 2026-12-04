using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Stickers in network games (<see cref="WeaponStickers"/>), with no new protocol version, so games before stickers
/// still play with these:
/// - a client's Hello carries sticker choices before the optional character choices. Older hosts ignore the tail.
/// - the host sends the stickers of every person's guns and of the guns on the ground in a message of its own,
///   Msg.Stickers, when they change and every 2 s, only to the games whose Hello brought stickers (an older game would
///   ignore it anyway).
/// With an older host (online rooms until their game host runs this code) a player still sees the stickers on their
/// own guns; others' do not show.
/// </summary>
public partial class NetSession
{
    const int MaxStickerText = WeaponStickers.MaxText;
    const float StickerCheckInterval = 0.2f; // the host looks for changes this often
    const float StickerResend = 2f;          // and sends the same list again this often (a lost packet, a new player)
    const byte StickerFormat = 1;            // a later layout of Msg.Stickers gets 2: a game skips formats it does not know

    /// <summary>-ds-no-sticker-net: this game acts like one from before stickers on the wire: no stickers in its Hello,
    /// none read from others' Hellos, no Msg.Stickers sent or read (tests of old and new games together).</summary>
    static readonly bool NoStickerNet = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-no-sticker-net") >= 0;

    byte[] lastStickerList;                  // host: the list last sent (without its sequence number)
    ushort stickerSequence;
    float nextStickerCheck, nextStickerResend;
    int stickerSequenceIn = -1;              // client: the last list taken (-1: take the next one, whatever it is)

    void StopStickerSharing()
    {
        lastStickerList = null;
        nextStickerCheck = nextStickerResend = 0f;
        stickerSequenceIn = -1;
        WeaponStickers.ForgetHost();
    }

    // A string after everything else in a packet: null when there is none (a game before it), or it is broken or too
    // long. Everything before it was read already, so a bad one costs only the stickers, never the join.
    static string ReadTrailingString(BinaryReader reader)
    {
        try
        {
            if (reader.BaseStream.Position >= reader.BaseStream.Length) return null;
            string text = reader.ReadString();
            return text.Length <= MaxStickerText ? text : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Host: a new player joined; one whose game reads Msg.Stickers gets the list at the next check.
    void NewStickerPeer(Peer peer)
    {
        if (peer.StickerChoices.Count > 0) Debug.Log($"[Stickers] {peer.Name}: {WeaponStickers.Encode(peer.StickerChoices)}");
        if (peer.KnowsStickers) nextStickerResend = 0f;
    }

    /// <summary>
    /// Host: a known player's Hello brought stickers. A game's stickers cannot change while it is connected (the
    /// inventory is only in the main menu), so they are taken only where it can have restarted (an online player coming
    /// back) and in the lobby, where no player has a gun model yet. During a match they are not taken: one player could
    /// otherwise make the host rebuild their gun on every packet.
    /// </summary>
    void TakeStickers(Peer peer, string tail, bool comingBack)
    {
        if (comingBack)
        {
            bool knew = peer.KnowsStickers;
            peer.KnowsStickers = tail != null;   // it may be an older game now
            tail ??= "";                         // which has no stickers
            if (peer.KnowsStickers && !knew) nextStickerResend = 0f;   // a newer one now: the list at the next check
        }
        if (tail == null || tail == peer.StickerTail) return;
        peer.StickerTail = tail;
        var choices = WeaponStickers.Decode(tail);
        if (WeaponStickers.Encode(choices) == WeaponStickers.Encode(peer.StickerChoices)) return;   // the same, written differently
        peer.StickerChoices = choices;
        if (peer.Player != null) peer.Player.Self.StickerChoices = choices;   // online: a player kept while it was away
        WeaponStickers.Changed();
        if (!comingBack && peer.StickersLogged) return;   // the log stays short whatever a game sends
        peer.StickersLogged |= !comingBack;
        Debug.Log($"[Stickers] {peer.Name}: {(choices.Count > 0 ? WeaponStickers.Encode(choices) : "none")}");
    }

    // Host, during a match: every 0.2 s the list is made again; a new one goes out at once (with the next sequence
    // number), the same one again every 2 s.
    void SendStickersIfDue()
    {
        if (NoStickerNet || gm.State == MatchState.Menu) return;
        float now = Time.unscaledTime;
        if (now < nextStickerCheck) return;
        nextStickerCheck = now + StickerCheckInterval;
        if (!Peers.Exists(p => !p.Away && p.KnowsStickers)) return;

        byte[] list = StickerList();
        bool changed = lastStickerList == null || !SameBytes(list, lastStickerList);
        if (!changed && now < nextStickerResend) return;
        if (changed)
        {
            stickerSequence++;
            lastStickerList = list;
        }
        nextStickerResend = now + StickerResend;
        byte[] packet = Packet(w =>
        {
            w.Write((byte)Msg.Stickers);
            w.Write(StickerFormat);
            w.Write(stickerSequence);
            w.Write(list);
        });
        foreach (var peer in Peers)
            if (!peer.Away && peer.KnowsStickers) Send(packet, peer.EndPoint);
    }

    // Every person (with stickers or not: a client can then tell "none" from "not known yet") and anyone else carrying
    // a gun with stickers (a bot playing for someone, a bot that picked one up): NetId, each slot's weapon and its
    // stickers; then the guns on the ground that have stickers. Under 700 bytes: one packet.
    byte[] StickerList()
    {
        var people = new List<Combatant>();
        foreach (var c in gm.Combatants)
        {
            if (c == null || people.Count >= 40) continue;
            if (c.IsHuman || WeaponStickers.Of(c, c.Primary).Length > 0 || WeaponStickers.Of(c, c.Secondary).Length > 0) people.Add(c);
        }
        var drops = gm.Drops.Items.FindAll(d => !string.IsNullOrEmpty(d.Stickers));
        if (drops.Count > 16) drops.RemoveRange(0, drops.Count - 16);
        return Packet(w =>
        {
            w.Write((byte)people.Count);
            foreach (var c in people)
            {
                w.Write((ushort)c.NetId);
                w.Write((byte)WeaponData.IndexOf(c.Primary?.Data));
                w.Write(WeaponStickers.Of(c, c.Primary));
                w.Write((byte)WeaponData.IndexOf(c.Secondary?.Data));
                w.Write(WeaponStickers.Of(c, c.Secondary));
            }
            w.Write((byte)drops.Count);
            foreach (var d in drops)
            {
                w.Write((ushort)d.Id);
                w.Write(WeaponStickers.Clean(d.Stickers));
            }
        });
    }

    static bool SameBytes(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    // Client: the host's list. An older or repeated one (by its sequence number) is skipped.
    void ReadStickers(BinaryReader r)
    {
        if (r.ReadByte() != StickerFormat) return;
        ushort sequence = r.ReadUInt16();
        if (stickerSequenceIn >= 0 && (short)(sequence - stickerSequenceIn) <= 0) return;
        int count = r.ReadByte();
        if (count > 64) return;
        var guns = new Dictionary<int, WeaponStickers.Carried>();
        for (int i = 0; i < count; i++)
        {
            int netId = r.ReadUInt16();
            var carried = new WeaponStickers.Carried { Primary = r.ReadByte(), PrimaryLetters = WeaponStickers.Clean(r.ReadString()) };
            carried.Secondary = r.ReadByte();
            carried.SecondaryLetters = WeaponStickers.Clean(r.ReadString());
            guns[netId] = carried;
        }
        int dropCount = r.ReadByte();
        if (dropCount > 32) return;
        var drops = new Dictionary<int, string>();
        for (int i = 0; i < dropCount; i++)
        {
            int id = r.ReadUInt16();
            string letters = WeaponStickers.Clean(r.ReadString());
            if (letters.Length > 0) drops[id] = letters;
        }
        stickerSequenceIn = sequence;
        // Logged when the number of players changes, not at every gun bought, picked up or dropped (a long log).
        if (WeaponStickers.SetFromHost(guns, drops) && count != stickerPlayersLogged)
        {
            stickerPlayersLogged = count;
            Debug.Log($"[Stickers] from the host: {count} players, {drops.Count} guns on the ground");
        }
    }

    int stickerPlayersLogged = -1;   // client: the number of players in the last list logged

    // Client, at a match's start and end: the list goes (NetIds start again), and the next one is taken whatever its
    // number (the host may send the same list again).
    void ForgetStickerTable()
    {
        WeaponStickers.ClearHostTable();
        stickerSequenceIn = -1;
        stickerPlayersLogged = -1;
    }
}
