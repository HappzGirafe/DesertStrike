using UnityEngine;

public enum Team { Terrorists, Swat }

public enum WeaponSlot { Primary, Secondary, Knife, Grenade }

/// <summary>
/// Static weapon definitions. Numbers are loosely based on classic CS 1.6 values.
/// </summary>
public class WeaponData
{
    public const int KevlarPrice = 650;
    public const int KevlarHelmetPrice = 1000;
    public const int DefuseKitPrice = 400;

    public string Id;
    public string Name;
    public WeaponSlot Slot;
    public int Price;
    public int Damage;
    public float FireInterval;
    public int MagSize;
    public int ReserveAmmo;
    public float ReloadTime;
    public float Spread;                  // random spread in degrees when standing still
    public float MoveSpread;              // extra spread at full running speed
    public float Recoil;                  // view kick per shot, in degrees
    public float Range = 200f;
    public bool Automatic;
    public bool SelectFire;               // right click switches between semi-auto and full-auto
    public float AutoSpread;              // extra spread while a select-fire weapon is on full-auto
    public int Pellets = 1;
    public float ZoomFov;                 // 0 = no scope
    public bool Explosive;                // fires a rocket that explodes instead of a bullet
    public float BlastRadius;
    public float ProjectileSpeed;
    public float ArmorPenetration = 0.5f; // share of damage that still reaches health through armor
    public float Pierce;                  // metres of solid its bullets go through (doors, a crate's corner); see Ballistics
    public float MoveSpeed = 5.6f;
    public int KillReward = 300;
    public int RoundAmmoBonus;            // free reserve ammo at the start of every round after the first
    public Team? TeamOnly;
    public float ShotPitch = 1f;
    public bool Muffled;                  // a muffler on every skin of it (WeaponModels): a quiet shot, hardly any flash
    public GrenadeKind Grenade;           // a grenade: what it does (MagSize: how many of it one can carry)
    // Damage by where a bullet hits, for weapons that set it (else: Damage, x4 to the head, x0.75 to the legs).
    public int HeadDamage;                // a headshot does this much
    public int BodyDamageMax;             // the body: Damage to this, at random
    public int LimbDamage, LimbDamageMax; // arms and legs: from LimbDamage to LimbDamageMax

    public bool IsMelee => Slot == WeaponSlot.Knife;
    public bool IsGrenade => Grenade != GrenadeKind.None;
    public bool AvailableTo(Team team) => TeamOnly == null || TeamOnly == team;
    /// <summary>How far away enemy bots hear a shot (metres); running steps carry 15 m.</summary>
    public float ShotNoise => IsMelee ? 6f : Muffled ? 25f : 60f;

    public float MovingSpreadMultiplier(float speed, bool crouching, bool scoped)
    {
        if (speed <= 0.1f) return 1f;
        float runSpeed = MoveSpeed * (scoped ? 0.55f : 1f);
        return crouching || speed <= runSpeed * 0.58f ? 1.05f : 1.15f;
    }

    public static readonly WeaponData Knife = new WeaponData
    {
        Id = "knife", Name = "Knife", Slot = WeaponSlot.Knife, Damage = 55, FireInterval = 0.5f,
        Range = 2.2f, ArmorPenetration = 0.85f, MoveSpeed = 6.2f, KillReward = 1500,
    };

    public static readonly WeaponData Glock = new WeaponData
    {
        Id = "glock", Name = "Glock-18", RoundAmmoBonus = 20, Slot = WeaponSlot.Secondary, Price = 200, Damage = 25,
        FireInterval = 0.15f, MagSize = 20, ReserveAmmo = 120, ReloadTime = 2.2f, Spread = 1.0f,
        MoveSpread = 2.5f, Recoil = 0.8f, ArmorPenetration = 0.47f, MoveSpeed = 6f,
        TeamOnly = Team.Terrorists, ShotPitch = 1.3f, Pierce = 0.28f,
    };

    public static readonly WeaponData Usp = new WeaponData
    {
        Id = "usp", Name = "USP", RoundAmmoBonus = 20, Slot = WeaponSlot.Secondary, Price = 200, Damage = 34,
        FireInterval = 0.17f, MagSize = 12, ReserveAmmo = 100, ReloadTime = 2.4f, Spread = 0.8f,
        MoveSpread = 2.5f, Recoil = 1.2f, ArmorPenetration = 0.5f, MoveSpeed = 6f,
        TeamOnly = Team.Swat, ShotPitch = 1.25f, Muffled = true, Pierce = 0.3f,
    };

    public static readonly WeaponData TecDc9 = new WeaponData
    {
        Id = "tec9", Name = "TEC-DC9", RoundAmmoBonus = 20, Slot = WeaponSlot.Secondary, Price = 500, Damage = 26,
        FireInterval = 0.09f, MagSize = 12, ReserveAmmo = 24, ReloadTime = 2f, Spread = 1.1f,
        MoveSpread = 2.5f, Recoil = 0.9f, SelectFire = true, AutoSpread = 1f, ArmorPenetration = 0.6f,
        MoveSpeed = 6f, TeamOnly = Team.Terrorists, ShotPitch = 1.2f, Pierce = 0.28f,
    };

    public static readonly WeaponData M1911 = new WeaponData
    {
        Id = "m1911", Name = "M1911", RoundAmmoBonus = 20, Slot = WeaponSlot.Secondary, Price = 500, Damage = 34,
        FireInterval = 0.12f, MagSize = 10, ReserveAmmo = 30, ReloadTime = 2.1f, Spread = 0.9f,
        MoveSpread = 2.5f, Recoil = 1.2f, SelectFire = true, AutoSpread = 1f, ArmorPenetration = 0.55f,
        MoveSpeed = 6f, TeamOnly = Team.Swat, ShotPitch = 1.1f, Pierce = 0.3f,
    };

    public static readonly WeaponData Deagle = new WeaponData
    {
        Id = "deagle", Name = "Desert Eagle", RoundAmmoBonus = 20, Slot = WeaponSlot.Secondary, Price = 700, Damage = 54,
        FireInterval = 0.3f, MagSize = 7, ReserveAmmo = 35, ReloadTime = 2.2f, Spread = 1.2f,
        MoveSpread = 4f, Recoil = 3f, ArmorPenetration = 0.93f, MoveSpeed = 5.9f, ShotPitch = 0.9f, Pierce = 0.45f,
    };

    // Very fast and cheap, but it sprays: a big spread even standing still.
    public static readonly WeaponData Uzi = new WeaponData
    {
        Id = "uzi", Name = "Uzi", RoundAmmoBonus = 48, Slot = WeaponSlot.Primary, Price = 1200, Damage = 22,
        FireInterval = 0.05f, MagSize = 24, ReserveAmmo = 96, ReloadTime = 2.2f, Spread = 3.2f,
        MoveSpread = 2.5f, Recoil = 0.5f, Automatic = true, ArmorPenetration = 0.5f, MoveSpeed = 6.1f,
        ShotPitch = 1.35f, Pierce = 0.26f,
    };

    public static readonly WeaponData Mp5 = new WeaponData
    {
        Id = "mp5", Name = "MP5", RoundAmmoBonus = 40, Slot = WeaponSlot.Primary, Price = 1500, Damage = 26,
        FireInterval = 0.08f, MagSize = 30, ReserveAmmo = 120, ReloadTime = 2.6f, Spread = 1.6f,
        MoveSpread = 2f, Recoil = 0.6f, Automatic = true, ArmorPenetration = 0.6f, MoveSpeed = 5.9f,
        ShotPitch = 1.15f, Pierce = 0.32f,
    };

    public static readonly WeaponData Shotgun = new WeaponData
    {
        Id = "shotgun", Name = "Pump Shotgun", RoundAmmoBonus = 8, Slot = WeaponSlot.Primary, Price = 1700, Damage = 22,
        FireInterval = 0.9f, MagSize = 8, ReserveAmmo = 32, ReloadTime = 3.2f, Spread = 3.825f,   // 15% less since 1.22.10 (4.5, 1)
        MoveSpread = 0.85f, Recoil = 4f, Range = 30f, Pellets = 9, ArmorPenetration = 0.75f,
        MoveSpeed = 5.5f, ShotPitch = 0.7f, Pierce = 0.22f,
    };

    public static readonly WeaponData Ak47 = new WeaponData
    {
        Id = "ak47", Name = "AK-47", RoundAmmoBonus = 40, Slot = WeaponSlot.Primary, Price = 2700, Damage = 36,
        FireInterval = 0.1f, MagSize = 30, ReserveAmmo = 90, ReloadTime = 2.5f, Spread = 0.6f,
        MoveSpread = 4.5f, Recoil = 1.1f, Automatic = true, ArmorPenetration = 0.77f, MoveSpeed = 5.5f,
        TeamOnly = Team.Terrorists, ShotPitch = 0.95f, Pierce = 0.55f,
    };

    public static readonly WeaponData M4a1 = new WeaponData
    {
        Id = "m4a1", Name = "M4A1", RoundAmmoBonus = 40, Slot = WeaponSlot.Primary, Price = 2700, Damage = 33,
        FireInterval = 0.09f, MagSize = 30, ReserveAmmo = 90, ReloadTime = 3.1f, Spread = 0.45f,
        MoveSpread = 4.5f, Recoil = 0.9f, Automatic = true, ArmorPenetration = 0.7f, MoveSpeed = 5.6f,
        TeamOnly = Team.Swat, ShotPitch = 1.05f, Pierce = 0.5f,
    };

    public static readonly WeaponData Awp = new WeaponData
    {
        Id = "awp", Name = "AWP", RoundAmmoBonus = 10, Slot = WeaponSlot.Primary, Price = 4750, Damage = 115,
        FireInterval = 1.45f, MagSize = 5, ReserveAmmo = 15, ReloadTime = 3.7f, Spread = 0.05f,
        MoveSpread = 6f, Recoil = 5f, ZoomFov = 20f, ArmorPenetration = 0.97f, MoveSpeed = 5f,
        KillReward = 100, ShotPitch = 0.6f, Pierce = 0.95f,
    };

    // The Dragunov: a semi-automatic sniper rifle, cheaper and faster than the AWP but weaker. Where it hits decides:
    // 110 to the head, 75-80 to the body, 20-30 to the arms and legs. Every round adds 15 rounds to its reserve.
    public static readonly WeaponData Svd = new WeaponData
    {
        Id = "svd", Name = "SVD", RoundAmmoBonus = 15, Slot = WeaponSlot.Primary, Price = 2900, Damage = 75,
        BodyDamageMax = 80, HeadDamage = 110, LimbDamage = 20, LimbDamageMax = 30,
        FireInterval = 0.45f, MagSize = 10, ReserveAmmo = 20, ReloadTime = 3.2f, Spread = 0.08f,
        MoveSpread = 5f, Recoil = 3.2f, ZoomFov = 24f, ArmorPenetration = 0.95f, MoveSpeed = 5.2f,
        ShotPitch = 0.72f, Pierce = 0.8f,
    };

    /// <summary>Damage is the blast damage at the center; it falls off to zero at the blast radius.</summary>
    public static readonly WeaponData Rpg = new WeaponData
    {
        Id = "rpg", Name = "RPG", RoundAmmoBonus = 5, Slot = WeaponSlot.Primary, Price = 10000, Damage = 220,
        FireInterval = 1f, MagSize = 1, ReserveAmmo = 14, ReloadTime = 3f, Spread = 0.6f,
        MoveSpread = 3f, Recoil = 6f, Explosive = true, BlastRadius = 6.5f, ProjectileSpeed = 40f,
        ArmorPenetration = 0.85f, MoveSpeed = 4.8f, KillReward = 100,
    };

    /// <summary>The C4: not a shop weapon, only used for its blast damage and in the kill feed.</summary>
    public static readonly WeaponData Bomb = new WeaponData
    {
        Id = "c4", Name = "C4", Slot = WeaponSlot.Knife, Damage = 500, ArmorPenetration = 0.9f, KillReward = 0,
    };

    // The grenades, by GrenadeKind (since 1.22.11; what they do is in Grenades). They are not in All, the list of guns that
    // the skins, stickers, market and cheats go through; the network sends them as 100 to 104 (IndexOf).
    public static readonly WeaponData Smoke = new WeaponData
    {
        Id = "smoke", Name = "Smoke grenade", Slot = WeaponSlot.Grenade, Grenade = GrenadeKind.Smoke, Price = 300, MagSize = 1,
        FireInterval = 0.8f, MoveSpeed = 6.1f,
    };

    public static readonly WeaponData Flash = new WeaponData
    {
        Id = "flash", Name = "Flashbang", Slot = WeaponSlot.Grenade, Grenade = GrenadeKind.Flash, Price = 200, MagSize = 2,
        FireInterval = 0.8f, MoveSpeed = 6.1f,
    };

    public static readonly WeaponData Decoy = new WeaponData
    {
        Id = "decoy", Name = "Decoy", Slot = WeaponSlot.Grenade, Grenade = GrenadeKind.Decoy, Price = 50, MagSize = 1,
        FireInterval = 0.8f, MoveSpeed = 6.1f,
    };

    public static readonly WeaponData Molotov = new WeaponData
    {
        Id = "molotov", Name = "Molotov", Slot = WeaponSlot.Grenade, Grenade = GrenadeKind.Molotov, Price = 400, MagSize = 1,
        FireInterval = 0.8f, MoveSpeed = 6.1f, ArmorPenetration = 1f,   // armor does not help against fire
    };

    /// <summary>The plain grenade (since 1.22.12). Damage is the blast's at its middle, as with the rocket: at someone's feet
    /// it takes nearly all of their health, with armor a good half.</summary>
    public static readonly WeaponData Frag = new WeaponData
    {
        Id = "frag", Name = "Grenade", Slot = WeaponSlot.Grenade, Grenade = GrenadeKind.Frag, Price = 300, MagSize = 1,
        FireInterval = 0.8f, MoveSpeed = 6.1f, Damage = 110, BlastRadius = 7f, ArmorPenetration = 0.6f,
    };

    /// <summary>By their number (<see cref="GrenadeKind"/>).</summary>
    public static readonly WeaponData[] Grenades = { Smoke, Flash, Decoy, Molotov, Frag };
    /// <summary>As the shop, the display and key 4 have them.</summary>
    public static readonly WeaponData[] GrenadesShown = { Frag, Smoke, Flash, Decoy, Molotov };
    public static WeaponData FindGrenade(string id) => System.Array.Find(Grenades, g => g.Id == id);
    const int FirstGrenade = 100;

    // Declared after the weapons above so they are already initialized.
    // New weapons go at the end: the network sends a weapon as its place in this list.
    public static readonly WeaponData[] All = { Knife, Glock, Usp, TecDc9, M1911, Deagle, Uzi, Mp5, Shotgun, Ak47, M4a1, Awp, Rpg, Svd };

    /// <summary>Position in <see cref="All"/> (used to send weapons over the network), 100 and up for the grenades; 255
    /// for none.</summary>
    public static int IndexOf(WeaponData weapon) =>
        weapon == null ? 255 : weapon.IsGrenade ? FirstGrenade + System.Array.IndexOf(Grenades, weapon) : System.Array.IndexOf(All, weapon);

    public static WeaponData FromIndex(int index) =>
        index >= 0 && index < All.Length ? All[index]
        : index >= FirstGrenade && index < FirstGrenade + Grenades.Length ? Grenades[index - FirstGrenade] : null;

    /// <summary>Finds a weapon by id ("ak47") or display name ("AK-47"), ignoring case.</summary>
    public static WeaponData Find(string idOrName)
    {
        foreach (var weapon in All)
            if (string.Equals(weapon.Id, idOrName, System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(weapon.Name, idOrName, System.StringComparison.OrdinalIgnoreCase))
                return weapon;
        return null;
    }
}
