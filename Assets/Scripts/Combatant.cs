using System;
using System.Collections.Generic;
using UnityEngine;

public class WeaponInstance
{
    public readonly WeaponData Data;
    public int Mag;
    public int Reserve;
    public bool AutoMode;   // only used by select-fire weapons
    public int SellPrice;   // what selling it back gives: the full price in the round it was bought, half after that
    public float LastShotAt = -100f;
    // The skin it shows (a skin id; "" = the weapon's plain look). Null: whatever its owner chose. A gun picked up
    // from the ground keeps the skin it had, and a network client gets every gun's skin from the host.
    public string Skin;
    // The stickers it shows ("" none; see WeaponStickers). Null: whatever its owner chose. A gun picked up from the
    // ground keeps the stickers it had.
    public string Stickers;

    /// <summary>A gun that has not fired for this many seconds fires its next shot exactly where it is aimed.</summary>
    public const float FirstShotRest = 3f;

    /// <summary>The next shot has no spread (rested <see cref="FirstShotRest"/> s; not the knife or a shotgun's pellets).</summary>
    public bool FirstShotReady => Data.Pellets == 1 && !Data.IsMelee && Time.time - LastShotAt >= FirstShotRest;

    /// <summary>A shotgun that has not fired for this many seconds shoots half as wide.</summary>
    public const float ShotgunRest = 2f;

    /// <summary>What the weapon's own spread (standing and moving) is multiplied by: a half for a rested shotgun (since
    /// 1.22.10), else 1. <paramref name="early"/>: seconds off the rest, for a shot that came over the network.</summary>
    public float RestFactor(float early = 0f) =>
        Data.Pellets > 1 && Time.time - LastShotAt >= ShotgunRest - early ? 0.5f : 1f;

    public bool IsAutomatic => Data.Automatic || (Data.SelectFire && AutoMode);
    public float Spread => Data.Spread + (Data.SelectFire && AutoMode ? Data.AutoSpread : 0f);

    public WeaponInstance(WeaponData data)
    {
        Data = data;
        Mag = data.MagSize;
        Reserve = data.ReserveAmmo;
    }
}

public enum HitResult { None, Hit, Kill }

/// <summary>Drives a combatant: the player on this PC, a bot, or (on the host) a player on another PC.</summary>
public interface ICombatantController
{
    void Respawn(Vector3 position, float yaw);
}

/// <summary>
/// Health, armor, money, weapons and stats for anyone who fights.
/// PlayerController, BotController and RemotePlayerController all drive one of these, so everyone plays
/// by the same rules. On a network client every combatant is a mirror: the host decides what happens to
/// it and the client only shows it (and sends its own player's shots and actions to the host).
/// </summary>
public partial class Combatant : MonoBehaviour
{
    public const float StandHeight = 1.8f;
    public const float CrouchHeight = 1.2f;
    /// <summary>How big whoever hides in hide and seek is, next to everyone else (since 1.22.14).</summary>
    public const float HiderSize = 0.5f;

    public string DisplayName;
    public Team Team;
    public bool IsPlayer;          // the person playing on this PC
    public bool IsHuman;           // a person (on this PC or another), not a bot
    public bool IsMirror;          // network client copy of a combatant the host runs
    public BotController Bot;      // host side: what plays it, if it is a bot
    public int NetId;
    public int SpawnCount;         // goes up on every respawn, so network copies can tell
    public int SkinSeed;           // picks the skins bots carry
    public string CharacterSkin { get; private set; } = CharacterSkins.DefaultId;
    public Dictionary<string, string> SkinChoices;   // weapon id -> skin id, for people
    public Dictionary<string, string> StickerChoices;   // weapon id -> stickers ("AB_C"), for people (WeaponStickers)
    public int Health;
    public int Armor;
    public bool Helmet;
    public bool HasDefuseKit;
    public int Money;
    public int Kills;
    public int Deaths;
    public float Height = StandHeight;
    public bool Scoped;            // looking through a scope right now (for "noscope" in the kill feed)
    public string LastResupply;    // free ammo given at the start of this round
    public bool Dummy;             // the tutorial's training bot: hits count, but it never gets hurt
    public int CheatFlags;         // host side: an admin's cheats the host carries out (Cheats.FlyFlag...)
    public string StandInFor;      // host side: a bot playing for this person, who left (GameManager.StandIn)
    public bool Ready;             // hide and seek: hidden, ready for the search (GameManager.SayReady)
    public float ProtectedUntil;   // Deathmatch: just back to life, nothing hurts them until then or until they fire
    public Transform Eye;
    public Transform Muzzle;

    public WeaponInstance Primary { get; private set; }
    public WeaponInstance Secondary { get; private set; }
    public WeaponInstance Knife { get; private set; }
    public WeaponInstance Current { get; private set; }

    public bool IsAlive => Health > 0;
    public bool IsReloading => reloadEndTime > 0f;
    public float ReloadProgress => IsReloading ? Mathf.Clamp01(1f - (reloadEndTime - Time.time) / Current.Data.ReloadTime) : 0f;

    /// <summary>1, or <see cref="HiderSize"/> while they hide in hide and seek: how tall and wide they are, and what can be hit
    /// (<see cref="Height"/> is in metres already). They run and jump as everyone does.</summary>
    public float Size => Team == Team.Terrorists && GameManager.Instance != null && GameManager.Instance.SmallHiders ? HiderSize : 1f;

    public Vector3 EyePosition => Eye != null ? Eye.position : transform.position + Vector3.up * (Height - 0.15f * Size);
    public Vector3 HeadPosition => transform.position + Vector3.up * (Height - 0.17f * Size);
    public Vector3 ChestPosition => transform.position + Vector3.up * (Height * 0.68f);

    public event Action WeaponChanged;
    public event Action<Combatant, int> Damaged;
    public event Action<Combatant> Died;

    // A returning player can inherit a stand-in's existing body. Setup reads this choice for new bodies.
    public void ChooseCharacterSkin(string name)
    {
        if (CharacterSkin == name) return;
        CharacterSkin = CharacterSkins.IsKnown(name) ? name : CharacterSkins.DefaultId;
        if (TryGetComponent<CharacterBody>(out var body)) body.SetCharacterSkin(CharacterSkin);
    }

    WeaponInstance previous;
    float nextFireTime;
    float reloadEndTime;
    float predictUntil;   // client: keep our own guess of the weapon state until the host has caught up

    /// <summary>Heals for a new round. Survivors keep their gear; everyone else restarts with a pistol.</summary>
    public void ResetForRound(bool keepGear)
    {
        Health = 100;
        reloadEndTime = 0f;
        LastResupply = null;
        // Guns kept from an earlier round sell for half their price (the free starting pistol for nothing).
        foreach (var weapon in new[] { Primary, Secondary })
            if (weapon != null) weapon.SellPrice = Mathf.Min(weapon.SellPrice, weapon.Data.Price / 2);
        if (!keepGear || Knife == null)
        {
            Armor = 0;
            Helmet = false;
            HasDefuseKit = false;
            Knife = new WeaponInstance(WeaponData.Knife);
            Secondary = new WeaponInstance(Team == Team.Terrorists ? WeaponData.Glock : WeaponData.Usp);
            Primary = null;
        }
        Current = null;
        previous = null;
        if (!keepGear || !GameManager.Instance.GrenadesOn) TakeAllGrenades();
        else if (!GameManager.Instance.InPlay(WeaponData.Frag)) TakeGrenades(GrenadeKind.Frag);
        Equip(BestSlot(), instant: true);
    }

    /// <summary>A round of hide and seek: only the knife, and for the seeker a pistol.</summary>
    public void ResetForHiding(bool seeker)
    {
        ResetForRound(false);
        if (!seeker) RemoveWeapon(WeaponSlot.Secondary);
    }

    /// <summary>Every gun loaded, and all its spare ammo (Deathmatch, at the start of a life).</summary>
    public void FillGuns()
    {
        foreach (var weapon in new[] { Primary, Secondary })
            if (weapon != null) weapon.Mag = weapon.Data.MagSize;
        FillSpareAmmo();
    }

    public void FillSpareAmmo()
    {
        if (Primary != null) Primary.Reserve = Mathf.Max(Primary.Reserve, Primary.Data.ReserveAmmo);
        if (Secondary != null) Secondary.Reserve = Mathf.Max(Secondary.Reserve, Secondary.Data.ReserveAmmo);
    }

    /// <summary>To the other side (hide and seek: the seeker changes every round), in its clothes.</summary>
    public void ChangeTeam(Team team, string character)
    {
        Team = team;
        CharacterSkin = CharacterSkins.IsKnown(character) ? character : CharacterSkins.DefaultId;
        if (TryGetComponent<CharacterBody>(out var body)) body.SetCharacterSkin(CharacterSkin);
    }

    /// <summary>
    /// Free ammo at the start of a round: each carried gun gets its <see cref="WeaponData.RoundAmmoBonus"/>
    /// added to its reserve. Returns what was added, e.g. "+20 Glock-18, +40 AK-47" (empty if nothing).
    /// </summary>
    public string AddRoundAmmo()
    {
        string added = "";
        foreach (var weapon in new[] { Primary, Secondary })
        {
            if (weapon == null || weapon.Data.RoundAmmoBonus <= 0) continue;
            weapon.Reserve += weapon.Data.RoundAmmoBonus;
            added += (added.Length > 0 ? ", " : "") + $"+{weapon.Data.RoundAmmoBonus} {weapon.Data.Name}";
        }
        LastResupply = added;
        return added;
    }

    public WeaponInstance Get(WeaponSlot slot)
    {
        switch (slot)
        {
            case WeaponSlot.Primary: return Primary;
            case WeaponSlot.Secondary: return Secondary;
            case WeaponSlot.Grenade: return Grenade;
            default: return Knife;
        }
    }

    public WeaponSlot BestSlot()
    {
        if (Primary != null && Primary.Mag + Primary.Reserve > 0) return WeaponSlot.Primary;
        if (Secondary != null && Secondary.Mag + Secondary.Reserve > 0) return WeaponSlot.Secondary;
        return WeaponSlot.Knife;
    }

    public bool Equip(WeaponSlot slot, bool instant = false)
    {
        var weapon = Get(slot);
        if (weapon == null || weapon == Current) return false;
        if (weapon.Data.IsGrenade) return EquipGrenade(weapon.Data.Grenade);
        SetCurrent(weapon, instant ? 0f : 0.4f);
        if (IsMirror)
        {
            HoldPrediction();
            GameManager.Instance.Net.SendAction(NetAction.Equip, (int)slot);
        }
        return true;
    }

    public bool EquipPrevious() => previous != null && Equip(previous.Data.Slot);

    public bool TryBuy(WeaponData weapon)
    {
        if (weapon.IsGrenade) return TryBuyGrenade(weapon);
        if (!weapon.AvailableTo(Team) || Money < weapon.Price) return false;
        if (Get(weapon.Slot)?.Data == weapon) return false;
        Money -= weapon.Price;
        var instance = new WeaponInstance(weapon) { SellPrice = weapon.Price };
        if (weapon.Slot == WeaponSlot.Primary) Primary = instance;
        else Secondary = instance;
        SetCurrent(instance, 0.4f);
        return true;
    }

    /// <summary>All weapons (Cheats): that gun, free, into its slot in place of the one there, and in hand (the knife:
    /// just in hand). Only for a combatant with the cheat (<see cref="CheatFlags"/>).</summary>
    public bool TakeCheatWeapon(WeaponData weapon)
    {
        if (weapon == null || weapon.IsGrenade || !IsAlive || (CheatFlags & Cheats.AllWeaponsFlag) == 0) return false;
        if (weapon.IsMelee || Get(weapon.Slot)?.Data == weapon) return Equip(weapon.Slot);
        var instance = new WeaponInstance(weapon) { SellPrice = 0 };
        if (weapon.Slot == WeaponSlot.Primary) Primary = instance;
        else Secondary = instance;
        SetCurrent(instance, 0.4f);
        return true;
    }

    static bool IsGunSlot(WeaponSlot slot) => slot == WeaponSlot.Primary || slot == WeaponSlot.Secondary;

    /// <summary>Sells the gun in a slot back (never the knife or a grenade) for its <see cref="WeaponInstance.SellPrice"/>.</summary>
    public bool TrySell(WeaponSlot slot)
    {
        var weapon = IsGunSlot(slot) ? Get(slot) : null;
        if (weapon == null) return false;
        Money = Mathf.Min(GameManager.MaxMoney, Money + weapon.SellPrice);
        if (slot == WeaponSlot.Primary) Primary = null;
        else Secondary = null;
        if (Current == weapon) SetCurrent(Get(BestSlot()), 0.4f);
        if (previous == weapon) previous = null;
        return true;
    }

    /// <summary>Takes the gun out of a slot (dropped on the ground): the hands go to the best weapon left.</summary>
    public void RemoveWeapon(WeaponSlot slot)
    {
        var weapon = IsGunSlot(slot) ? Get(slot) : null;
        if (weapon == null) return;
        if (slot == WeaponSlot.Primary) Primary = null;
        else Secondary = null;
        if (previous == weapon) previous = null;
        if (Current == weapon) SetCurrent(Get(BestSlot()), 0.4f);
    }

    /// <summary>A gun from the ground: into its slot, and into the hands.</summary>
    public void GiveWeapon(WeaponInstance weapon)
    {
        if (weapon.Data.Slot == WeaponSlot.Primary) Primary = weapon;
        else if (weapon.Data.Slot == WeaponSlot.Secondary) Secondary = weapon;
        else return;
        SetCurrent(weapon, 0.4f);
    }

    public bool TryBuyArmor(bool withHelmet)
    {
        int price;
        if (withHelmet)
        {
            if (Armor >= 100 && Helmet) return false;
            price = Armor >= 100 ? WeaponData.KevlarHelmetPrice - WeaponData.KevlarPrice : WeaponData.KevlarHelmetPrice;
        }
        else
        {
            if (Armor >= 100) return false;
            price = WeaponData.KevlarPrice;
        }
        if (Money < price) return false;
        Money -= price;
        Armor = 100;
        Helmet |= withHelmet;
        return true;
    }

    public bool TryBuyDefuseKit()
    {
        if (Team != Team.Swat || HasDefuseKit || Money < WeaponData.DefuseKitPrice) return false;
        Money -= WeaponData.DefuseKitPrice;
        HasDefuseKit = true;
        return true;
    }

    public bool CanFire => IsAlive && Current != null && !IsReloading && Time.time >= nextFireTime
                           && (Current.Data.IsMelee || Current.Mag > 0);

    /// <param name="fireRateSlack">For shots from another PC: one may arrive this share of the weapon's interval
    /// early (the network does not deliver them evenly), but the next one is then due a whole interval later, so on
    /// average they come no faster than the weapon fires.</param>
    public bool TryFire(Vector3 direction, float spreadDegrees, float fireRateSlack = 0f)
    {
        if (!IsAlive || Current == null || IsReloading) return false;
        if (Time.time < nextFireTime - fireRateSlack * Current.Data.FireInterval) return false;
        if (!Current.Data.IsMelee && Current.Mag <= 0) return false;
        if (Current.Data.IsGrenade) return ThrowGrenade(direction, near: spreadDegrees > 0.5f);

        var weapon = Current.Data;
        nextFireTime = Mathf.Max(nextFireTime, Time.time) + weapon.FireInterval;
        Current.LastShotAt = Time.time;
        ProtectedUntil = 0f;
        if (!weapon.IsMelee) Current.Mag--;

        Vector3 origin = EyePosition;
        Vector3 tracerFrom = Muzzle != null ? Muzzle.position : origin;
        SoundFX.PlayShot(weapon, origin, IsPlayer);
        if (!weapon.IsMelee) Effects.MuzzleFlash(tracerFrom, weapon.Muffled);

        var gm = GameManager.Instance;
        if (IsMirror)
        {
            // Network client: the host does the actual shooting.
            HoldPrediction();
            gm.Net.SendFire(direction, spreadDegrees);
            return true;
        }

        gm.Net.RecordFire(this, weapon, tracerFrom);
        if (weapon.Explosive)
            Rocket.Launch(this, origin, Ballistics.ApplySpread(direction, spreadDegrees), weapon);
        else
            for (int i = 0; i < weapon.Pellets; i++)
                Ballistics.Fire(this, origin, Ballistics.ApplySpread(direction, spreadDegrees), weapon, tracerFrom);

        gm.ReportNoise(origin, Team, weapon.ShotNoise);
        return true;
    }

    public bool StartReload()
    {
        var weapon = Current;
        if (weapon == null || weapon.Data.IsMelee || IsReloading || weapon.Mag >= weapon.Data.MagSize || weapon.Reserve <= 0)
            return false;
        reloadEndTime = Time.time + weapon.Data.ReloadTime;
        SoundFX.Play(SoundFX.Reload, EyePosition, IsPlayer ? 0.5f : 0.4f, 1f, !IsPlayer, 25f);
        if (IsMirror)
        {
            HoldPrediction();
            GameManager.Instance.Net.SendAction(NetAction.Reload, 0);
        }
        return true;
    }

    /// <param name="share">How much of its damage the bullet still does (less after it went through something).</param>
    public HitResult TakeHit(Combatant attacker, WeaponData weapon, Vector3 point, out bool headshot, float share = 1f)
    {
        headshot = false;
        if (!CanBeHurtBy(attacker)) return HitResult.None;

        float height = point.y - transform.position.y, size = Size;
        headshot = !weapon.IsMelee && height > Height - 0.32f * size;
        float damage = weapon.Damage;
        // An arm: off to the side of the body, between the hips and the shoulders (only weapons with limb damage).
        Vector2 side = new Vector2(point.x - transform.position.x, point.z - transform.position.z);
        bool arm = weapon.LimbDamage > 0 && height > Height * 0.42f && side.magnitude > 0.3f * size;
        if (headshot) damage = weapon.HeadDamage > 0 ? weapon.HeadDamage : damage * 4f;
        else if (height < Height * 0.42f || arm)
            damage = weapon.LimbDamage > 0 ? UnityEngine.Random.Range(weapon.LimbDamage, weapon.LimbDamageMax + 1) : damage * 0.75f;
        else if (weapon.BodyDamageMax > weapon.Damage) damage = UnityEngine.Random.Range(weapon.Damage, weapon.BodyDamageMax + 1);
        return ApplyDamage(attacker, weapon, damage * share, headshot);
    }

    public HitResult TakeExplosion(Combatant attacker, WeaponData weapon, float damage) =>
        CanBeHurtBy(attacker) ? ApplyDamage(attacker, weapon, damage, false) : HitResult.None;

    // Teammates can only hurt each other with friendly fire on; your own rocket always can. In hide and seek only the
    // seeker finds the others.
    bool CanBeHurtBy(Combatant attacker)
    {
        if (!IsAlive || IsMirror || Time.time < ProtectedUntil) return false;
        var gm = GameManager.Instance;
        if (gm.Mode == GameMode.HideAndSeek) return attacker != null && attacker.Team == Team.Swat && Team == Team.Terrorists && !gm.Hiding;
        return attacker == null || attacker == this || attacker.Team != Team || gm.FriendlyFire;
    }

    HitResult ApplyDamage(Combatant attacker, WeaponData weapon, float damage, bool headshot)
    {
        if ((CheatFlags & Cheats.HealthFlag) != 0)
        {
            Damaged?.Invoke(attacker, 0);   // infinite health (Cheats): hit, never hurt
            return HitResult.Hit;
        }
        if (Dummy)
        {
            Damaged?.Invoke(attacker, 0);
            GameManager.Instance.Tutorial?.OnDummyHit();
            return HitResult.Hit;
        }
        if (GameManager.Instance.Mode == GameMode.HideAndSeek) damage = 1000f;   // found: one hit is enough
        if (Armor > 0 && (!headshot || Helmet))
        {
            float toHealth = damage * weapon.ArmorPenetration;
            Armor = Mathf.Max(0, Armor - Mathf.CeilToInt((damage - toHealth) * 0.5f));
            damage = toHealth;
        }

        int amount = Mathf.Max(1, Mathf.RoundToInt(damage));
        Health = Mathf.Max(0, Health - amount);
        Damaged?.Invoke(attacker, amount);
        if (Health > 0) return HitResult.Hit;

        Deaths++;
        reloadEndTime = 0f;
        Died?.Invoke(attacker);
        GameManager.Instance.OnKilled(this, attacker, weapon, headshot);
        return HitResult.Kill;
    }

    // ----------------------------------------------------------------- network client copies

    /// <summary>Client: keep our own guess of slot, ammo and reload for a moment after acting on them.</summary>
    public void HoldPrediction() => predictUntil = Time.time + 0.35f;

    public void ApplyNetLoadout(WeaponData primary, WeaponData secondary, WeaponSlot slot, int mag, int reserve,
                                float reloadProgress, bool autoMode, int primarySell, int secondarySell,
                                string primarySkin, string secondarySkin, string knifeSkin)
    {
        string shownSkin = Current?.Skin;
        if (Knife == null) Knife = new WeaponInstance(WeaponData.Knife);
        if (Primary?.Data != primary) Primary = primary != null ? new WeaponInstance(primary) : null;
        if (Secondary?.Data != secondary) Secondary = secondary != null ? new WeaponInstance(secondary) : null;
        if (Primary != null)
        {
            Primary.SellPrice = primarySell;
            Primary.Skin = primarySkin;
        }
        if (Secondary != null)
        {
            Secondary.SellPrice = secondarySell;
            Secondary.Skin = secondarySkin;
        }
        Knife.Skin = knifeSkin;

        bool predicting = Time.time < predictUntil;
        var wanted = predicting && Current != null && Get(Current.Data.Slot) == Current ? Current : Get(slot) ?? Knife;
        bool changed = wanted != Current;
        if (changed)
        {
            previous = Current;
            Current = wanted;
        }
        else if (Current.Skin != shownSkin) changed = true;   // the same gun with another skin (one picked up)
        if (!predicting && Current.Data.Slot == slot)
        {
            Current.Mag = mag;
            Current.Reserve = reserve;
            Current.AutoMode = autoMode;
            reloadEndTime = reloadProgress > 0f ? Time.time + (1f - reloadProgress) * Current.Data.ReloadTime : 0f;
        }
        if (changed) WeaponChanged?.Invoke();
    }

    public void ApplyNetHealth(int health)
    {
        int old = Health;
        Health = health;
        if (health < old) Damaged?.Invoke(null, old - health);
        if (old > 0 && health <= 0)
        {
            reloadEndTime = 0f;
            Died?.Invoke(null);
        }
    }

    void SetCurrent(WeaponInstance weapon, float drawDelay)
    {
        if (weapon != null && weapon.Data.IsGrenade) GameManager.Instance.Grenades.News = true;   // the other games hear at once which one
        previous = Current;
        Current = weapon;
        reloadEndTime = 0f;
        nextFireTime = Time.time + drawDelay;
        WeaponChanged?.Invoke();
    }

    void Update()
    {
        if (!IsMirror) PutAwayAfterThrow();
        if (reloadEndTime > 0f && Time.time >= reloadEndTime)
        {
            reloadEndTime = 0f;
            if (IsMirror) return;   // the host sends the new ammo counts
            int take = Mathf.Min(Current.Data.MagSize - Current.Mag, Current.Reserve);
            Current.Mag += take;
            Current.Reserve -= take;
        }
    }
}
