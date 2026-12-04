using System;

/// <summary>
/// The characters for the Terrorist and SWAT loadouts: one unlocks both teams on the same account. Since 1.22.7 they
/// are not sold: they come out of the Ice case (online-server/tokens.py), and whoever bought one before keeps it.
/// </summary>
public static class CharacterSkins
{
    public const string DefaultId = "Default";
    public const string ShopId = "character";
    // What the three Christmas characters cost until 1.22.7 (the server's SHOP keeps it for admins; Tools/
    // check_skin_prices.py compares it).
    public const int Price = 3000;
    // Indices are network IDs (NetCharacterSkin: 0 to 7). Append new models at the end to keep existing IDs stable.
    public static readonly string[] All = { DefaultId, "Santa Claus", "Christmas Elf", "Grinch", "Ice Mummy" };

    public static bool IsKnown(string id) => Array.IndexOf(All, id) >= 0;

    /// <summary>A character's name in a short list, like the Ice case's chances ("Grinch, Santa or Elf").</summary>
    public static string ShortName(string id) => id == "Santa Claus" ? "Santa" : id == "Christmas Elf" ? "Elf" : id;

    public static bool CanUse(string id)
    {
        if (id == DefaultId) return true;
        var online = GameManager.Instance?.Online;
        return IsKnown(id) && Accounts.IsOnline && online?.User?.id == Accounts.CurrentId
            && online.Owns(ShopId, id);
    }

    static string ProfileKey(Team team) => team == Team.Swat ? "character_swat" : "character_t";

    public static string Equipped(Team team)
    {
        string choice = Accounts.EquippedSkin(ProfileKey(team));
        return CanUse(choice) ? choice : DefaultId;
    }

    public static bool Equip(Team team, string id)
    {
        if (!CanUse(id)) return false;
        Accounts.SetEquippedSkin(ProfileKey(team), id);
        return true;
    }
}
