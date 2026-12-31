using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bots in the modes without a bomb (since 1.22.11, <see cref="GameMode"/>). In Deathmatch they walk from one place of the map
/// to another until they see or hear someone. In hide and seek a hiding bot runs to a corner, crouches there and runs away as
/// soon as it sees a seeker, to a corner out of their sight; a seeking one goes from one likely corner to the next and looks
/// about.
/// </summary>
public partial class BotController
{
    // ----------------------------------------------------------------- Deathmatch

    /// <summary>Off to somewhere else on the map (its next life, or it got to where it was going).</summary>
    public void Roam()
    {
        if (!(GameManager.Instance.SomePlace(transform.position, 14f) is Vector3 place))
        {
            StartHunting();
            return;
        }
        Plan(new List<Vector3> { place }, place + (place - transform.position).normalized * 8f, Time.time);
        waypointDeadline = Time.time + FlatDistance(transform.position, place) / 3f + 12f;
    }

    // ----------------------------------------------------------------- hiding

    /// <summary>Where this bot hides, or is on its way to (far away when it does not).</summary>
    public Vector3 HidesAt { get; private set; } = new Vector3(0f, -999f, 0f);
    Vector3 hideLook;
    bool hidden, running;   // running: from a seeker
    float hideBy, nextLook, nextEscape, understands;
    float sawSeekerAt = -99f;                                                                 // the last time it saw one ...
    readonly Dictionary<Combatant, float> seekersSeen = new Dictionary<Combatant, float>();   // ... and each of them
    static readonly List<Combatant> after = new List<Combatant>();
    static int plannedInFrame;

    bool CrouchesToHide => hidden && Self.Team == Team.Terrorists;

    /// <summary>Tests: in its corner, keeping still; on the run from a seeker.</summary>
    internal bool IsHidden => hidden;
    internal bool RunsFromSeeker => running;

    /// <summary>A round of hide and seek begins and it hides, away from where the seeker starts.</summary>
    public void StartHiding(Vector3 seeker)
    {
        sawSeekerAt = -99f;
        seekersSeen.Clear();
        var gm = GameManager.Instance;
        GoAndHide(gm.PickHidingPlace(this, seeker, 14f, outOfSight: true) ?? gm.PickHidingPlace(this, seeker, 14f), 45f);
    }

    void GoAndHide(GameManager.HidingPlace? to, float within)
    {
        hidden = running = false;
        hideBy = Time.time + within;
        if (to is GameManager.HidingPlace spot)
        {
            HidesAt = spot.Place;
            hideLook = spot.Look;
            return;
        }
        HidesAt = transform.position;   // none known: it ducks where it is
        hideLook = transform.position + transform.forward * 5f;
    }

    void PlayHider(GameManager gm)
    {
        if (!gm.Hiding) WatchForSeekers(gm);   // until the search begins they stand and see nothing
        if (!hidden)
        {
            agent.updateRotation = true;
            MoveTo(HidesAt);
            if (FlatDistance(transform.position, HidesAt) > 0.5f && Time.time < hideBy) return;
            // There, but one of them is still after it: on to the next place.
            if (running && Chased && (plannedInFrame == Time.frameCount || RunFrom(gm))) return;
            hidden = true;
            running = false;
            Self.Ready = true;
        }
        Halt();
        float sweep = Mathf.Sin(Time.time * 0.5f + GetInstanceID() * 0.37f) * 20f;
        // Running steps or a shot, from somewhere it can see: it looks there.
        if (Time.time < alertUntil && Ballistics.CanSee(Self.EyePosition, alertPosition + Vector3.up * 1.2f)) TurnTowards(alertPosition, 240f, sweep * 0.5f);
        else TurnTowards(hideLook, 140f, sweep);
    }

    // ----------------------------------------------------------------- running from a seeker

    const float RunsFrom = 60f, RunsAnyway = 35f;   // metres: farther away than RunsAnyway only when the seeker looks its way
    const float OnItsHeels = 1.5f;                  // seconds since it saw one of them: they are still after it

    bool Chased => Time.time - sawSeekerAt < OnItsHeels;

    // Since 1.22.17 every bot that hides runs as soon as it sees a seeker (until then only some did, once the seeker had looked
    // at them from near for a while), and runs on until it is out of sight.
    void WatchForSeekers(GameManager gm)
    {
        if (Time.time >= nextLook)
        {
            nextLook = Time.time + gm.Seldom(0.1f);
            var seekers = Everyone.Alive(Team.Swat);
            Vector3 here = transform.position;
            for (int i = 0; i < seekers.Count; i++)
            {
                var seeker = seekers.Spots[i].Who;
                if ((seekers.Spots[i].Feet - here).sqrMagnitude > (RunsFrom + 3f) * (RunsFrom + 3f) || seeker == null || !Sees(seeker)) continue;
                // It takes a moment to understand what it sees, unless one was after it a moment ago.
                if (Time.time - sawSeekerAt > 6f) understands = Time.time + skill.Reaction * Random.Range(0.8f, 1.4f);
                sawSeekerAt = seekersSeen[seeker] = Time.time;
            }
        }
        if (!Chased || Time.time < understands || Time.time < nextEscape) return;
        if (!running || !RunsAway(gm)) RunFrom(gm);
    }

    bool Sees(Combatant seeker)
    {
        if (!seeker.IsAlive) return false;
        Vector3 eye = Self.EyePosition, to = seeker.ChestPosition - eye, flat = new Vector3(to.x, 0f, to.z);
        float distance = to.magnitude;
        if (distance > RunsFrom || (distance > RunsAnyway && Vector3.Angle(seeker.transform.forward, -flat) > 55f)) return false;
        // In front of it, or right beside it. One that runs looks back for them.
        if (distance > 4f && !running && Vector3.Angle(transform.forward, flat) > 65f) return false;
        return distance <= 1.6f || Ballistics.CanSee(eye, seeker.ChestPosition) || Ballistics.CanSee(eye, seeker.HeadPosition);
    }

    // The seekers it saw lately: as far as it knows, all there are.
    List<Combatant> After(GameManager gm)
    {
        after.Clear();
        foreach (var seeker in gm.Seekers)
            if (seeker.IsAlive && seekersSeen.TryGetValue(seeker, out float at) && Time.time - at < 5f) after.Add(seeker);
        return after;
    }

    // Whether its way still leads away from them: they are not ahead, would not be there first and do not see its end.
    bool RunsAway(GameManager gm)
    {
        foreach (var seeker in After(gm))
        {
            Vector3 them = seeker.transform.position, to = them - transform.position;
            if (to.magnitude < 14f && Vector3.Dot(agent.velocity.normalized, to.normalized) > 0.4f) return false;
            if (Vector3.Distance(them, HidesAt) < Vector3.Distance(transform.position, HidesAt)
                || Ballistics.CanSee(seeker.EyePosition, HidesAt + Vector3.up * (0.8f * Self.Size))) return false;
        }
        return true;
    }

    bool RunFrom(GameManager gm)
    {
        if (plannedInFrame == Time.frameCount) return false;   // one bot a frame: it takes a while
        plannedInFrame = Time.frameCount;
        nextEscape = Time.time + 0.5f;
        if (!(gm.PickEscape(this, After(gm)) is GameManager.HidingPlace place)) return false;
        GoAndHide(place, 25f);
        running = true;
        return true;
    }

    // ----------------------------------------------------------------- seeking

    readonly List<Vector3> toSearch = new List<Vector3>();   // corners it has not looked into yet
    Vector3? searching;
    float searchBy, lookAboutUntil, lookFrom;

    /// <summary>A round of hide and seek begins and it seeks.</summary>
    public void StartSeeking()
    {
        HidesAt = new Vector3(0f, -999f, 0f);
        hidden = running = false;
        toSearch.Clear();
        searching = null;
        lookAboutUntil = 0f;
    }

    // It notices someone in a corner from only so far away (they keep still and crouch, and the small ones are easily missed).
    float SeekingSight => (skill.SightRange >= 170f ? 40f : skill.SightRange >= 140f ? 30f : skill.SightRange >= 100f ? 22f : 15f)
                          * (GameManager.Instance.SmallHiders ? 0.7f : 1f);

    void PlaySeeker(GameManager gm)
    {
        if (gm.Hiding)
        {
            Halt();
            return;
        }
        if (Time.time >= nextScan)
        {
            nextScan = Time.time + gm.Seldom(0.12f);
            Scan();
        }
        ManageAmmo();
        if (target != null && target.IsAlive && targetVisible)
        {
            Fight();
            return;
        }
        if (target != null && target.IsAlive && Time.time - lastSeenTime < ChaseFor)
        {
            Chase();
            return;
        }
        target = null;
        if (Time.time < lookAboutUntil)
        {
            Halt();
            TurnTowards(transform.position + Quaternion.Euler(0f, lookFrom + (lookAboutUntil - Time.time) * 200f, 0f) * Vector3.forward, 260f);
            return;
        }
        if (!searching.HasValue && !NextCorner(gm)) return;
        agent.updateRotation = true;
        MoveTo(searching.Value);
        bool there = FlatDistance(transform.position, searching.Value) < 2.2f;
        if (!there && Time.time < searchBy) return;
        searching = null;
        if (!there) return;
        lookFrom = transform.eulerAngles.y;
        lookAboutUntil = Time.time + Random.Range(0.7f, 1.4f);
    }

    // The nearest corner it has not been to, more or less.
    bool NextCorner(GameManager gm)
    {
        if (toSearch.Count == 0)
            foreach (var spot in gm.HidingPlaces) toSearch.Add(spot.Place);
        if (toSearch.Count == 0)
        {
            Halt();
            return false;
        }
        int next = 0;
        float best = float.MaxValue;
        for (int i = 0; i < toSearch.Count; i++)
        {
            float cost = FlatDistance(transform.position, toSearch[i]) + Mathf.Abs(transform.position.y - toSearch[i].y) * 3f + Random.Range(0f, 8f);
            foreach (var other in gm.Seekers)
                if (other != Self && other.IsAlive && FlatDistance(other.transform.position, toSearch[i]) < 12f) cost += 25f;   // they look there
            if (cost >= best) continue;
            best = cost;
            next = i;
        }
        searching = toSearch[next];
        toSearch.RemoveAt(next);
        searchBy = Time.time + best / 3f + 10f;
        return true;
    }

    /// <summary>It took over for a person who left (GameManager.StandIn) in one of these modes.</summary>
    public void PlanTakeoverInMode()
    {
        var gm = GameManager.Instance;
        if (gm.Mode == GameMode.Deathmatch) Roam();
        else if (Self.Team == Team.Swat) StartSeeking();
        else if (Self.IsAlive) GoAndHide(gm.PickHidingPlace(this, gm.Seeker != null ? gm.Seeker.transform.position : transform.position, 10f), 30f);
    }
}
