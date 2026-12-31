using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where the living players of both teams stand, read once a frame into plain numbers. The bots' eyes go through all their
/// enemies several times a second and their ears at every shot; asking hundreds of Unity objects for their places again and
/// again took most of every frame in the matches without the player limit (250 against 250: 110 of 170 milliseconds).
///
/// What changes within the frame (someone dies, leaves or goes to the other team) is not in it: whoever finds one of them
/// here asks <see cref="Spot.Who"/> before doing anything to them.
/// </summary>
public static class Everyone
{
    public struct Spot
    {
        public Combatant Who;
        public BotController Bot;   // null: a person
        public Vector3 Feet, Chest;
    }

    public class Side
    {
        public Spot[] Spots = new Spot[16];
        public int Count;
    }

    static readonly Side terrorists = new Side(), swat = new Side();
    static int frame = -1, many = -1;

    /// <summary>The living ones of a team, in the order of <see cref="GameManager.Combatants"/>.</summary>
    public static Side Alive(Team team)
    {
        var all = GameManager.Instance.Combatants;
        if (frame != Time.frameCount || many != all.Count) Read(all);
        return team == Team.Terrorists ? terrorists : swat;
    }

    public static Side EnemiesOf(Team team) => Alive(team == Team.Terrorists ? Team.Swat : Team.Terrorists);

    static void Read(List<Combatant> all)
    {
        frame = Time.frameCount;
        many = all.Count;
        int before = terrorists.Count, beforeToo = swat.Count;
        terrorists.Count = swat.Count = 0;
        foreach (var c in all)
        {
            if (!c.IsAlive) continue;
            var side = c.Team == Team.Terrorists ? terrorists : swat;
            if (side.Count == side.Spots.Length) Array.Resize(ref side.Spots, side.Count * 2);
            side.Spots[side.Count++] = new Spot { Who = c, Bot = c.Bot, Feet = c.transform.position, Chest = c.ChestPosition };
        }
        Forget(terrorists, before);
        Forget(swat, beforeToo);
    }

    // Not holding on to those who are not there any more.
    static void Forget(Side side, int before)
    {
        if (before > side.Count) Array.Clear(side.Spots, side.Count, before - side.Count);
    }
}
