using UnityEngine;

/// <summary>
/// The grenades a combatant carries (since 1.22.11): up to four, one of a kind but two flashbangs. Each kind is a
/// weapon of its own in the fourth slot (its magazine is how many there are); key 4 takes one out, and the next kind when
/// one is out already. Thrown like a shot (<see cref="TryFire"/>), and a moment later the gun is back in the hands.
/// </summary>
public partial class Combatant
{
    public const int MaxGrenades = 4;
    public float BurntAt = -1f;         // host: when a fire last hurt them (Grenades)
    const float PutAwayAfter = 0.45f;   // from the throw until the gun comes back

    readonly WeaponInstance[] grenades = new WeaponInstance[WeaponData.Grenades.Length];   // by kind (null: none of it)
    GrenadeKind chosenGrenade;
    WeaponInstance beforeGrenade;       // what Q went back to before a grenade was taken out (it does again after the throw)
    float putAwayAt;

    public int GrenadeCount(GrenadeKind kind) => kind == GrenadeKind.None ? 0 : grenades[(int)kind - 1]?.Mag ?? 0;

    public int GrenadesCarried
    {
        get
        {
            int count = 0;
            foreach (var grenade in grenades) count += grenade?.Mag ?? 0;
            return count;
        }
    }

    /// <summary>The grenade in the hands (also just after the throw), or the one key 4 takes out; null without any.</summary>
    public WeaponInstance Grenade
    {
        get
        {
            if (Current != null && Current.Data.IsGrenade) return Current;
            if (GrenadeCount(chosenGrenade) > 0) return grenades[(int)chosenGrenade - 1];
            foreach (var shown in WeaponData.GrenadesShown)
                if (GrenadeCount(shown.Grenade) > 0) return grenades[(int)shown.Grenade - 1];
            return null;
        }
    }

    /// <summary>The kind held right now, or None.</summary>
    public GrenadeKind HeldGrenade => Current != null ? Current.Data.Grenade : GrenadeKind.None;

    public bool HasRoomFor(WeaponData grenade) =>
        grenade.IsGrenade && GrenadeCount(grenade.Grenade) < grenade.MagSize && GrenadesCarried < MaxGrenades;

    bool TryBuyGrenade(WeaponData grenade)
    {
        if (!GameManager.Instance.InPlay(grenade) || Money < grenade.Price || !HasRoomFor(grenade)) return false;
        Money -= grenade.Price;
        AddGrenade(grenade);
        return true;
    }

    /// <summary>One more of that kind, for nothing (bought already, or a test's).</summary>
    public void AddGrenade(WeaponData grenade)
    {
        int slot = (int)grenade.Grenade - 1;
        if (grenades[slot] == null) grenades[slot] = new WeaponInstance(grenade) { Mag = 0, Reserve = 0 };
        grenades[slot].Mag++;
    }

    /// <summary>Takes a grenade of that kind into the hands.</summary>
    public bool EquipGrenade(GrenadeKind kind)
    {
        if (GrenadeCount(kind) <= 0) return false;
        var grenade = grenades[(int)kind - 1];
        if (grenade == Current) return false;
        chosenGrenade = kind;
        if (HeldGrenade == GrenadeKind.None) beforeGrenade = previous;
        SetCurrent(grenade, 0.4f);
        if (IsMirror)
        {
            HoldPrediction();
            GameManager.Instance.Net.SendAction(NetAction.Equip, 2 + (int)kind);   // 3 and up: a kind of grenade
        }
        return true;
    }

    /// <summary>Key 4: a grenade into the hands, or with one there the next kind there is.</summary>
    public bool NextGrenade()
    {
        if (HeldGrenade == GrenadeKind.None) return Grenade != null && EquipGrenade(Grenade.Data.Grenade);
        var shown = WeaponData.GrenadesShown;
        int at = System.Array.IndexOf(shown, Current.Data);
        for (int i = 1; i < shown.Length; i++)
        {
            var kind = shown[(at + i) % shown.Length].Grenade;
            if (GrenadeCount(kind) > 0 && EquipGrenade(kind)) return true;
        }
        return false;
    }

    /// <summary>None left (a new life; or nobody may have them now): out of the hands too.</summary>
    public void TakeAllGrenades()
    {
        System.Array.Clear(grenades, 0, grenades.Length);
        chosenGrenade = GrenadeKind.None;
        putAwayAt = 0f;
        if (Current != null && Current.Data.IsGrenade && Knife != null) SetCurrent(Get(BestSlot()), 0.4f);
    }

    /// <summary>None of a kind that nobody may have now (the plain grenade, when someone's game does not know it).</summary>
    public void TakeGrenades(GrenadeKind kind)
    {
        var gone = grenades[(int)kind - 1];
        if (gone == null) return;
        grenades[(int)kind - 1] = null;
        if (chosenGrenade == kind) chosenGrenade = GrenadeKind.None;
        if (Current != gone) return;
        putAwayAt = 0f;
        if (Knife != null) SetCurrent(Get(BestSlot()), 0.4f);
    }

    // The throw: with all one's strength, or half of it (near: right click). Where the match runs the grenade flies from
    // here; a network client asks the host with the same message as a shot (its spread says which: 0 far, 1 near).
    bool ThrowGrenade(Vector3 direction, bool near)
    {
        var grenade = Current;
        nextFireTime = Time.time + grenade.Data.FireInterval;
        grenade.LastShotAt = Time.time;
        grenade.Mag--;
        SoundFX.Play(SoundFX.Throw, EyePosition, IsPlayer ? 0.45f : 0.6f, near ? 0.9f : 1f, !IsPlayer, 18f);
        var gm = GameManager.Instance;
        if (IsMirror)
        {
            HoldPrediction();
            gm.Net.SendFire(direction, near ? 1f : 0f);
            return true;
        }
        gm.Grenades.Throw(this, grenade.Data, EyePosition, direction, near);
        putAwayAt = Time.time + PutAwayAfter;
        return true;
    }

    // A moment after the throw: back to what was in the hands before (or the best gun).
    void PutAwayAfterThrow()
    {
        if (putAwayAt <= 0f || Time.time < putAwayAt) return;
        putAwayAt = 0f;
        if (Current == null || !Current.Data.IsGrenade || Current.Mag > 0 && Time.time - Current.LastShotAt > 1f) return;
        for (int i = 0; i < grenades.Length; i++)
            if (grenades[i] != null && grenades[i].Mag <= 0) grenades[i] = null;
        var before = previous != null && !previous.Data.IsGrenade && Get(previous.Data.Slot) == previous ? previous : Get(BestSlot());
        bool more = Current.Mag > 0;
        SetCurrent(before, 0.35f);
        if (!more) previous = beforeGrenade != null && !beforeGrenade.Data.IsGrenade && Get(beforeGrenade.Data.Slot) == beforeGrenade ? beforeGrenade : null;
    }

    /// <summary>A network client: how many of each kind this combatant has (two bits a kind) and which it holds, as the host
    /// says.</summary>
    public void ApplyNetGrenades(int counts, GrenadeKind held)
    {
        bool predicting = Time.time < predictUntil;
        for (int i = 0; i < grenades.Length; i++)
        {
            int count = (counts >> (2 * i)) & 3;
            if (count > 0)
            {
                if (grenades[i] == null) grenades[i] = new WeaponInstance(WeaponData.Grenades[i]) { Mag = 0, Reserve = 0 };
                if (!(predicting && grenades[i] == Current)) grenades[i].Mag = count;
            }
            else if (grenades[i] != null && grenades[i] != Current) grenades[i] = null;
        }
        if (held == GrenadeKind.None || predicting) return;
        chosenGrenade = held;
        var weapon = grenades[(int)held - 1];
        if (weapon == null || Current == null || weapon == Current || !Current.Data.IsGrenade) return;
        previous = Current;
        Current = weapon;
        WeaponChanged?.Invoke();
    }
}
