using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Things a client asks the host to do for its player.</summary>
public enum NetAction : byte { Reload = 1, Equip, AutoMode, BuyWeapon, BuyArmor, BuyDefuseKit, DropBomb, SellWeapon, DropWeapon, PickUp, Cheats, CheatsForEveryone, CheatWeapon, Ready }

/// <summary>One combatant as the host describes it in a snapshot.</summary>
public struct NetCombatantState
{
    public int NetId;
    public string Name;
    public string CharacterSkin;
    public Team Team;
    public bool IsHuman, Helmet, HasKit, Scoped, AutoMode;
    public Vector3 Position;
    public float Yaw, Height, Reload;
    public int Health, Armor, Money, Kills, Deaths, Mag, Reserve, SpawnCount;
    public int PrimarySell, SecondarySell;   // what selling each gun back would give
    public WeaponData Primary, Secondary;
    public WeaponSlot Slot;
    public string PrimarySkin, SecondarySkin, KnifeSkin;   // skin ids ("" = the plain look)
}

// A character's network id (its place in CharacterSkins.All, 0 to 7) in three bits. In a snapshot's flags byte: bits
// 5-7. In the optional Hello tail's choices byte: the Terrorist look in bits 0-1 and 4, the SWAT look in bits 2-3 and 5.
// Games before 1.22.7 read two bits a look (flags bits 5-6, choices bits 0-1 and 2-3), so they show the default for a
// look from id 4 on (the Ice Mummy) and nothing else changes; older hosts send zero in the bits they do not use.
static class NetCharacterSkin
{
    public static int Encode(string name)
    {
        int id = System.Array.IndexOf(CharacterSkins.All, name);
        return id >= 0 && id <= 7 ? id : 0;
    }

    /// <summary>The character with this id; the default for one this game does not have (a newer game's).</summary>
    public static string Decode(int id) => id >= 0 && id < CharacterSkins.All.Length ? CharacterSkins.All[id] : CharacterSkins.DefaultId;

    /// <summary>A combatant's character in the snapshot's flags byte (bits 5-7).</summary>
    public static int ToFlags(string name) => Encode(name) << 5;

    public static string FromFlags(int flags) => Decode((flags >> 5) & 7);

    /// <summary>Both teams' characters in the Hello's choices byte (the room may put the player in either team).</summary>
    public static byte Choices(string terrorist, string swat)
    {
        int t = Encode(terrorist), s = Encode(swat);
        return (byte)((t & 3) | ((s & 3) << 2) | ((t >> 2) << 4) | ((s >> 2) << 5));
    }

    public static string FromChoices(byte choices, Team team) => Decode(team == Team.Swat
        ? ((choices >> 2) & 3) | (((choices >> 5) & 1) << 2)
        : (choices & 3) | (((choices >> 4) & 1) << 2));

    public static byte EquippedChoices() => Choices(CharacterSkins.Equipped(Team.Terrorists), CharacterSkins.Equipped(Team.Swat));
}

/// <summary>The skin ids in one snapshot, written once: the guns name theirs by number (0: the plain look).</summary>
public class SkinTable
{
    readonly List<string> ids = new List<string> { "" };
    readonly Dictionary<string, int> numbers = new Dictionary<string, int> { [""] = 0 };

    public int Add(string id)
    {
        id ??= "";
        if (numbers.TryGetValue(id, out int number)) return number;
        if (ids.Count >= 255) return 0;
        numbers[id] = ids.Count;
        ids.Add(id);
        return ids.Count - 1;
    }

    public string this[int number] => number >= 0 && number < ids.Count ? ids[number] : "";

    /// <summary>About how long it is when written.</summary>
    public int Bytes
    {
        get
        {
            int bytes = 1;
            for (int i = 1; i < ids.Count; i++) bytes += ids[i].Length + 1;
            return bytes;
        }
    }

    public void Write(BinaryWriter writer)
    {
        writer.Write((byte)(ids.Count - 1));
        for (int i = 1; i < ids.Count; i++) writer.Write(ids[i]);
    }

    public static SkinTable Read(BinaryReader reader)
    {
        var table = new SkinTable();
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++) table.ids.Add(reader.ReadString());
        return table;
    }
}

/// <summary>The round and score as the host describes them in a snapshot.</summary>
public struct NetMatchState
{
    public MatchState State;
    public int Round, TerroristWins, SwatWins, RoundsToWin;
    public float Remaining, BuyTimeLeft, MessageLeft;
    public string Banner, Message;
    public Team? LastWinner;
    public bool FriendlyFire;
    public string MapId;
    public string ClosedSite;   // null, "A" or "B" (small matches)
    public bool Warmup;
    public bool CheatsForEveryone;   // an admin let every player in this match use cheats
}

static class NetIO
{
    public static void Write(this BinaryWriter writer, Vector3 value)
    {
        writer.Write(value.x);
        writer.Write(value.y);
        writer.Write(value.z);
    }

    public static Vector3 ReadVector3(this BinaryReader reader) =>
        new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
