using System;
using System.IO;
using System.Net;
using UnityEngine;

/// <summary>
/// Packets bigger than one may be (NetSession.MaxPacket), since 1.22.17: a snapshot of more than about 25 players, which there
/// are only in an admin's match without the player limit (<see cref="GameManager.PlayerLimitOff"/>). The host cuts it into pieces
/// (Msg.Part: a number for the packet, which piece this is and how many there are), and the guest's game puts them together
/// again. When one gets lost, so is that snapshot: the next one comes a moment later. Older games skip messages they do not
/// know, so those with more players than ever before are not let in (<see cref="TooOldFor"/>).
/// </summary>
public partial class NetSession
{
    const int PartSize = 1200;

    ushort bigPackets;                      // host: how many went out in pieces
    byte[][] parts;                         // client: the pieces of the newest one ...
    int partsOf = -1, partsMissing;         // ... its number, and how many are still to come
    float partsAt;

    // The more players, the longer a snapshot (about 55 bytes each) and the fewer of them.
    float SnapshotEvery => gm.Combatants.Count <= 40 ? SnapshotInterval : gm.Combatants.Count <= 80 ? 1f / 20f : 1f / 15f;

    void ForgetParts()
    {
        parts = null;
        partsOf = -1;
    }

    void SendBig(byte[] packet, Peer peer)
    {
        if (packet.Length <= MaxPacket || !peer.KnowsParts)
        {
            Send(packet, peer.EndPoint);
            return;
        }
        bigPackets++;
        int count = (packet.Length + PartSize - 1) / PartSize;
        for (int i = 0; i < count; i++)
        {
            int length = Math.Min(PartSize, packet.Length - i * PartSize);
            var part = new byte[5 + length];
            part[0] = (byte)Msg.Part;
            part[1] = (byte)bigPackets;
            part[2] = (byte)(bigPackets >> 8);
            part[3] = (byte)i;
            part[4] = (byte)count;
            Buffer.BlockCopy(packet, i * PartSize, part, 5, length);
            Send(part, peer.EndPoint);
        }
    }

    // Client: they may come in any order, and some not at all.
    void TakePart(BinaryReader r, IPEndPoint from)
    {
        int number = r.ReadUInt16(), index = r.ReadByte(), count = r.ReadByte();
        if (number != partsOf)
        {
            // A late one of an older packet (not after a second without any: the host may have begun to count again).
            if (partsOf >= 0 && (short)(number - partsOf) < 0 && Time.unscaledTime - partsAt < 1f) return;
            partsOf = number;
            parts = new byte[count][];
            partsMissing = count;
        }
        partsAt = Time.unscaledTime;
        if (parts == null || index >= parts.Length || parts[index] != null) return;
        parts[index] = r.ReadBytes(MaxPacket);
        if (--partsMissing > 0) return;

        var whole = new MemoryStream();
        foreach (var part in parts) whole.Write(part, 0, part.Length);
        parts = null;   // all of it is there: another copy of a piece is not wanted
        whole.Position = 0;
        if (whole.Length == 0 || whole.GetBuffer()[0] == (byte)Msg.Part) return;
        using (var reader = new BinaryReader(whole)) ClientReceive(reader, from);
    }
}
