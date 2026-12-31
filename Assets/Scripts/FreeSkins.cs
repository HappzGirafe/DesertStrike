using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The free skins are earned (since 1.22.17): every five kills with a gun unlock one of its free skins, every kill with the
/// knife one of the knife's, and the player picks which one (the inventory's rows, GameUI). Free are those that cost no Tokens
/// and come out of no case or Advent door. A weapon's default look needs nothing, and a skin that was worn before stays.
///
/// It is kept among the account's chosen skins, as "free/ak47": "3|Arctic|Jungle" (the kills towards the next one, then those
/// unlocked), so an online account has them on every device; a guest's are on this device only.
/// </summary>
public static class FreeSkins
{
    const string KeyStart = "free/";
    const float SaveEvery = 30f;   // seconds, while a round goes on

    static readonly Dictionary<WeaponData, int> unsaved = new Dictionary<WeaponData, int>();   // kills since the last Save
    static float unsavedSince;
    static Combatant me;       // in a match another game runs: this player there, and their kills so far
    static int myKills;

    /// <summary>The weapon that got enough kills for another of its free skins last, and when (unscaled): a note says so.</summary>
    public static WeaponData LastReady { get; private set; }
    public static float LastReadyAt { get; private set; } = -100f;

    static FreeSkins() => Application.quitting += Save;

    /// <summary>How many kills with the weapon unlock one of its free skins.</summary>
    public static int Needed(WeaponData weapon) => weapon.Slot == WeaponSlot.Knife ? 1 : 5;

    /// <summary>What a weapon's kills and unlocked skins are saved as (WeaponSkins.Saved).</summary>
    public static string KeyOf(WeaponData weapon) => KeyStart + weapon.Id;
    public static bool IsKey(string key) => key != null && key.StartsWith(KeyStart, StringComparison.Ordinal);

    public static bool IsFree(WeaponSkin skin)
    {
        if (skin == null || skin.Shared || skin.TokenPrice > 0 || skin.AdventReward || skin.FromCase != null) return false;
        var weapon = WeaponData.Find(skin.WeaponId);
        return weapon != null && skin != WeaponSkins.DefaultFor(weapon);
    }

    /// <summary>False for a free skin the player has not unlocked yet; true for all others (WeaponSkins.CanUse asks more).</summary>
    public static bool Unlocked(WeaponSkin skin)
    {
        if (!IsFree(skin) || Same(skin.Id, WeaponSkins.Saved(skin.WeaponId))) return true;
        return Read(WeaponSkins.Saved(KeyStart + skin.WeaponId)).Skins.Exists(id => Same(id, skin.Id));
    }

    /// <summary>The kills with the weapon that have not unlocked anything yet.</summary>
    public static int Kills(WeaponData weapon) =>
        Read(WeaponSkins.Saved(KeyOf(weapon))).Kills + (unsaved.TryGetValue(weapon, out int more) ? more : 0);

    /// <summary>Enough kills for one of its skins, and one left to unlock.</summary>
    public static bool Ready(WeaponData weapon) => Kills(weapon) >= Needed(weapon) && Locked(weapon) > 0;

    static int Locked(WeaponData weapon) => WeaponSkins.For(weapon).FindAll(skin => !Unlocked(skin)).Count;

    /// <summary>Unlocks a free skin for the kills it takes; false when they are not enough.</summary>
    public static bool Unlock(WeaponSkin skin)
    {
        var weapon = WeaponData.Find(skin.WeaponId);
        if (weapon == null || Unlocked(skin) || Kills(weapon) < Needed(weapon)) return false;
        Save();
        var (kills, skins) = Read(WeaponSkins.Saved(KeyOf(weapon)));
        skins.Add(skin.Id);
        Write(weapon, kills - Needed(weapon), skins);
        Debug.Log($"[Skins] Unlocked {weapon.Name} | {skin.Name} with {Needed(weapon)} kill(s)");
        return true;
    }

    /// <summary>Before another skin is equipped: the one worn until now stays unlocked, also when it is from before these had
    /// to be earned (or an older game with the same account put it on).</summary>
    public static void KeepWorn(WeaponData weapon)
    {
        var worn = WeaponSkins.Find(weapon, WeaponSkins.Saved(weapon.Id) ?? "");
        if (!IsFree(worn)) return;
        var (kills, skins) = Read(WeaponSkins.Saved(KeyOf(weapon)));
        if (skins.Exists(id => Same(id, worn.Id))) return;
        skins.Add(worn.Id);
        Write(weapon, kills, skins);
    }

    /// <summary>The player killed an enemy with the weapon.</summary>
    public static void OnKill(WeaponData weapon)
    {
        if (weapon == null || Edition.Demo) return;   // the demo has no inventory
        int kills = Kills(weapon), needed = Needed(weapon);
        if (kills >= Locked(weapon) * needed) return;   // enough for all that are left
        if (unsaved.Count == 0) unsavedSince = Time.unscaledTime;
        unsaved[weapon] = (unsaved.TryGetValue(weapon, out int more) ? more : 0) + 1;
        if ((kills + 1) % needed != 0) return;
        LastReady = weapon;
        LastReadyAt = Time.unscaledTime;
        Debug.Log($"[Skins] {kills + 1} kill(s) with the {weapon.Name}: a free skin is ready");
    }

    /// <summary>In a match another game runs, each snapshot brings everyone's kills and the kill feed: this player's new ones
    /// are the newest in the feed with their name.</summary>
    public static void CountFromHost(Combatant player, List<KillFeedEntry> feed)
    {
        if (player != me || player == null || player.Kills < myKills)   // just joined, or a new match
        {
            me = player;
            myKills = player != null ? player.Kills : 0;
            return;
        }
        for (int i = feed.Count - 1; i >= 0 && myKills < player.Kills; i--)
        {
            var kill = feed[i];
            if (kill.Killer != player.DisplayName || kill.KillerTeam == kill.VictimTeam) continue;
            myKills++;
            OnKill(kill.Weapon == GameManager.FoundText ? WeaponData.Usp : Array.Find(WeaponData.All, w => w.Name == kill.Weapon));
        }
        myKills = player.Kills;
    }

    /// <summary>Saves the kills where a moment's work on the disk does not show: between rounds and in the menu, else now and then.</summary>
    public static void SaveSometimes(MatchState state)
    {
        if (unsaved.Count > 0 && (state != MatchState.Live || Time.unscaledTime - unsavedSince > SaveEvery)) Save();
    }

    static void Save()
    {
        foreach (var pair in unsaved)
        {
            var (kills, skins) = Read(WeaponSkins.Saved(KeyOf(pair.Key)));
            Write(pair.Key, kills + pair.Value, skins);
        }
        unsaved.Clear();
    }

    /// <summary>Two saved values for one weapon (an account's and what this computer brings to it): all that is unlocked in either.</summary>
    public static string Together(string a, string b)
    {
        var (kills, skins) = Read(a);
        var (otherKills, others) = Read(b);
        foreach (string id in others)
            if (!skins.Exists(had => Same(had, id))) skins.Add(id);
        return Text(Mathf.Max(kills, otherKills), skins);
    }

    static (int Kills, List<string> Skins) Read(string saved)
    {
        var skins = new List<string>((saved ?? "").Split('|'));
        int.TryParse(skins[0], out int kills);
        skins.RemoveAt(0);
        return (Mathf.Max(0, kills), skins);
    }

    static void Write(WeaponData weapon, int kills, List<string> skins) => WeaponSkins.SaveFor(KeyOf(weapon), Text(kills, skins));

    static string Text(int kills, List<string> skins) => skins.Count > 0 ? $"{kills}|{string.Join("|", skins)}" : kills.ToString();

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
