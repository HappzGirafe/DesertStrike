using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// What a bot does while it reloads (since 1.22.10; it used to stand where it was, or run on at the enemy). With an enemy
/// about it goes behind the nearest cover it can reach in time, crouches when that is low, and stays there until the gun is
/// loaded; then it goes back to the fight, or to its post. At its post with nobody about it steps behind something near.
/// Where there is nothing to hide behind it dodges (or crouches), and it never just stands: a bot that keeps still while it
/// reloads crouches.
/// </summary>
public partial class BotController
{
    // Places are tried in rings round the bot, about this far apart, a few in every frame.
    static readonly float[] CoverRings = { 0f, 1.2f, 2.2f, 3.2f, 4.4f, 5.8f, 7.4f, 9.2f, 11f, 13f };
    const float CoverSpacing = 1.1f;
    const int PlacesPerFrame = 24;
    const float EyeAbove = Combatant.StandHeight - 0.18f;

    bool reloading;                    // it was reloading in the last frame
    Vector3? cover;                    // where it reloads
    bool coverLow;                     // that place hides it only while it crouches
    bool coverCrouch;                  // crouches behind high cover too (some do)
    bool atCover;
    Vector3? coverPost;                // the post it left to hide: it goes back there
    float hidingSince, nextCoverSearch;
    float hurtAt = -99f;               // last shot at by someone it did not see
    bool still;                        // stands still (Halt), rather than walking or dodging

    // The search under way: the ring and the place in it to try next (-1: no search), and the best place so far.
    int searchRing = -1, searchPlace;
    bool fromPost;                     // for the end of what it watches at its post, not for an enemy
    float searchReach, bestCost;
    Vector3 searchFrom, bestPlace;
    bool bestLow;
    readonly List<Vector3> threats = new List<Vector3>();   // the eyes to hide from
    readonly List<Vector3> taken = new List<Vector3>();     // where its teammates are, or are going to hide
    static NavMeshPath coverPath;

    /// <summary>Crouched for the reload (or shot at through a window): behind low cover, or because it keeps still in the open.</summary>
    bool CrouchesToReload => ((Self.IsReloading && !ReloadInTheOpen) || ducking) && still && (!atCover || coverLow || coverCrouch);

    /// <summary>On its way to cover: running, not crouched as at the post it leaves.</summary>
    bool RunsToCover => cover.HasValue && !atCover;

    void ForgetCover()
    {
        reloading = atCover = false;
        cover = coverPost = null;
        searchRing = -1;
        hurtAt = -99f;
        ForgetWindow();
    }

    /// <summary>With an enemy about: everything it does during a reload. False when there is something else to do.</summary>
    bool HideFromEnemy()
    {
        if (!Self.IsReloading || ReloadInTheOpen)
        {
            if (reloading) EndReload();
            return false;
        }
        bool seen = target != null && target.IsAlive && targetVisible;
        if (!reloading) BeginReload(seen);

        bool about = seen || (target != null && target.IsAlive && Time.time - lastSeenTime < 5f)
                     || (Time.time < alertUntil && (Time.time - hurtAt < 5f || FlatDistance(transform.position, alertPosition) < 25f));
        if (!about && !cover.HasValue) return false;   // at its post: HideAtPost

        if (about && fromPost)   // an enemy after all: hide from that one
        {
            fromPost = atCover = false;
            cover = null;
            searchRing = -1;
            nextCoverSearch = 0f;
        }

        // A planted bomb does not wait: SWAT only hide from someone they see, with time enough left to defuse it.
        if (Self.Team == Team.Swat && BombIsUrgent() && (!(seen || atCover) || GameManager.Instance.Bomb.TimeLeft < 18f))
        {
            cover = coverPost = null;
            searchRing = -1;
            return false;
        }

        // Someone is on it, and the gun is far from loaded: the pistol, unless cover is a step or two away.
        float left = (1f - Self.ReloadProgress) * Self.Current.Data.ReloadTime;
        if (seen && left > 1f && Self.Current.Data.Slot == WeaponSlot.Primary && Self.Secondary != null && Self.Secondary.Mag > 0
            && FlatDistance(transform.position, target.transform.position) < 14f
            && !(cover is Vector3 near && !atCover && FlatDistance(transform.position, near) < 2.5f))
        {
            Self.Equip(WeaponSlot.Secondary);
            return false;
        }
        return Hide(seen, left);
    }

    /// <summary>At its post with nobody about: reloads behind something near, else crouched where it is.</summary>
    bool HideAtPost() => Self.IsReloading && !ReloadInTheOpen && Hide(false, (1f - Self.ReloadProgress) * Self.Current.Data.ReloadTime, atPost: true);

    bool Hide(bool seen, float left, bool atPost = false)
    {
        // Seen where it hides: that is no cover. Look for another place.
        if (searchRing < 0 && Time.time >= nextCoverSearch && (!cover.HasValue || (seen && atCover))) StartCoverSearch(left, atPost);
        if (searchRing >= 0) SearchCover();

        if (cover is Vector3 place)
        {
            float away = FlatDistance(transform.position, place);
            if (!atCover && away > 0.4f)
            {
                MoveTo(place);
                // The last steps (and all of them with an enemy in sight) facing where the enemy is, else running ahead.
                if ((seen || away < 3f) && threats.Count > 0) TurnTowards(threats[0], skill.TurnSpeed);
                else agent.updateRotation = true;
                return true;
            }
            atCover = true;
            Halt();
            if (threats.Count > 0) TurnTowards(threats[0], skill.TurnSpeed * 0.6f);
            return true;
        }
        if (atPost) return false;   // nothing near: it watches on, crouched (CrouchesToReload)

        // Nothing to hide behind: a moving target is hard to hit, and a crouched one is smaller.
        if (seen && skill.Strafe) Strafe();
        else Halt();
        if (threats.Count > 0) TurnTowards(threats[0], skill.TurnSpeed);
        return true;
    }

    void BeginReload(bool seen)
    {
        reloading = true;
        atCover = fromPost = false;
        cover = coverPost = null;
        searchRing = -1;
        coverCrouch = Random.value < 0.6f;
        nextCoverSearch = Time.time + (seen ? skill.Reaction * 0.5f : 0f);
        hidingSince = Time.time;
    }

    // Loaded (or another gun is in hand): back to its post, or after the enemy it hid from.
    void EndReload()
    {
        reloading = false;
        searchRing = -1;
        if (cover.HasValue)
        {
            waypointDeadline += Time.time - hidingSince;   // the time away does not count against the way it was going
            if (coverPost is Vector3 post && routeIndex >= route.Count && !hunting && GameManager.Instance.Bomb.Carrier != Self)
            {
                if (FlatDistance(transform.position, post) > 0.8f)
                {
                    route.Add(post);
                    postReAdded = true;
                    waitUntil = 0f;
                    waypointDeadline = Time.time + 30f;
                }
            }
            else if (target != null && target.IsAlive && !targetVisible && Time.time - lastSeenTime < 10f)
            {
                alertPosition = lastSeenPosition;
                alertUntil = Time.time + 5f;
            }
        }
        cover = coverPost = null;
        atCover = false;
    }

    // ----------------------------------------------------------------- finding a place

    void StartCoverSearch(float left, bool atPost)
    {
        fromPost = atPost;
        FindThreats(atPost);
        searchRing = searchPlace = 0;
        searchFrom = transform.position;
        // As far as it can get before the gun is loaded; from its post, only to something close by.
        searchReach = Mathf.Clamp(agent.speed * left * 0.9f, 2.5f, atPost ? 4.5f : 14f);
        taken.Clear();
        var mates = Everyone.Alive(Self.Team);
        for (int i = 0; i < mates.Count; i++)
        {
            if (ReferenceEquals(mates.Spots[i].Who, Self)) continue;
            var bot = mates.Spots[i].Bot;
            Vector3 place = bot != null && bot.cover.HasValue ? bot.cover.Value : mates.Spots[i].Feet;
            if (FlatDistance(place, searchFrom) < searchReach + 2f) taken.Add(place);
        }
        bestCost = float.MaxValue;
        nextCoverSearch = Time.time + 0.7f;
    }

    // The enemies it sees now, else where it last saw or heard one; at its post, the far end of what it watches.
    void FindThreats(bool atPost)
    {
        threats.Clear();
        Vector3 eye = Self.EyePosition;
        if (atPost)
        {
            Vector3 along = holdLook - transform.position;
            along.y = 0f;
            along = along.sqrMagnitude > 0.01f ? along.normalized : transform.forward;
            eye = transform.position + Vector3.up * EyeAbove;
            float far = Physics.Raycast(eye, along, out var wall, 30f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)
                ? wall.distance - 0.5f : 30f;
            if (far > 3f) threats.Add(eye + along * far);
            return;
        }
        var enemies = Everyone.EnemiesOf(Self.Team);
        int looks = GameManager.Instance.Crowded ? 24 : int.MaxValue;   // in a crowd it does not look at every one of them
        for (int i = 0; i < enemies.Count && looks > 0; i++)
        {
            if (threats.Count >= 3) break;
            var other = enemies.Spots[i].Who;
            Vector3 to = enemies.Spots[i].Chest - eye;
            if (to.sqrMagnitude > skill.SightRange * skill.SightRange) continue;
            if (!ReferenceEquals(other, target) && Vector3.Angle(transform.forward, new Vector3(to.x, 0f, to.z)) > 90f) continue;
            if (other == null || !other.IsAlive || other.Team == Self.Team) continue;
            looks--;
            if (!Ballistics.CanSee(eye, other.HeadPosition) && !Ballistics.CanSee(eye, other.ChestPosition)) continue;
            Vector3 eyes = other.transform.position + Vector3.up * Mathf.Max(other.Height - 0.18f, 1f);
            if (other == target) threats.Insert(0, eyes);   // the one it fights first: it faces that one
            else threats.Add(eyes);
        }
        if (threats.Count > 0) return;
        bool knows = target != null && Time.time - lastSeenTime < 5f;
        threats.Add((knows ? lastSeenPosition : alertPosition) + Vector3.up * EyeAbove);
    }

    // A few places in every frame, the nearest ring first, until no ring left can be nearer than the best place found.
    void SearchCover()
    {
        if (threats.Count == 0)
        {
            searchRing = -1;
            return;
        }
        for (int tried = 0; tried < PlacesPerFrame; tried++)
        {
            if (searchRing >= CoverRings.Length || CoverRings[searchRing] > searchReach || CoverRings[searchRing] >= bestCost)
            {
                EndCoverSearch();
                return;
            }
            float radius = CoverRings[searchRing];
            int places = Mathf.Max(1, Mathf.RoundToInt(2f * Mathf.PI * radius / CoverSpacing));
            float angle = 2f * Mathf.PI * (searchPlace + 0.5f * (searchRing % 2)) / places;
            TryCover(searchFrom + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius, radius);
            if (++searchPlace < places) continue;
            searchPlace = 0;
            searchRing++;
        }
    }

    void TryCover(Vector3 point, float radius)
    {
        if (!NavMesh.SamplePosition(point, out var ground, 0.9f, NavMesh.AllAreas) || Mathf.Abs(ground.position.y - searchFrom.y) > 2.5f) return;
        Vector3 place = ground.position;
        float cost = radius > 0f ? FlatDistance(searchFrom, place) : 0f;
        foreach (var eye in threats)
        {
            float there = FlatDistance(place, eye), here = FlatDistance(searchFrom, eye);
            if (radius > 0f && there < 3f && there < here) return;   // not into the enemy's arms
            cost += Mathf.Max(0f, here - there) * 0.6f / threats.Count;
        }
        if (cost >= bestCost) return;
        if (!Hides(place, out bool low)) return;
        if (low) cost += 0.8f;   // high cover is still cover when the enemy comes nearer
        if (cost >= bestCost) return;
        foreach (var other in taken)
            if (FlatDistance(place, other) < 0.9f && Mathf.Abs(place.y - other.y) < 1.5f) return;
        if (radius > 0f)
        {
            coverPath ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(transform.position, place, NavMesh.AllAreas, coverPath) || coverPath.status != NavMeshPathStatus.PathComplete) return;
            float length = 0f;
            var corners = coverPath.corners;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            if (length > searchReach) return;
            cost += Mathf.Max(0f, length - FlatDistance(searchFrom, place));   // the way round
            if (cost >= bestCost) return;
        }
        bestCost = cost;
        bestPlace = place;
        bestLow = low;
    }

    // Whether a crouched bot there is out of all the enemies' sight: its head, and its body to both sides. low: a standing
    // one is not.
    bool Hides(Vector3 place, out bool low)
    {
        low = false;
        foreach (var eye in threats)
        {
            if (!Covers(eye, place, Combatant.CrouchHeight)) return false;
            low |= !Covers(eye, place, Combatant.StandHeight);
        }
        return true;
    }

    static bool Covers(Vector3 eye, Vector3 place, float height)
    {
        if (Ballistics.HasLineOfSight(eye, place + Vector3.up * (height - 0.17f))) return false;
        Vector3 across = Vector3.Cross(Vector3.up, place - eye);
        across.y = 0f;
        across = across.normalized * 0.28f;
        Vector3 chest = place + Vector3.up * (height * 0.68f);
        return !Ballistics.HasLineOfSight(eye, chest + across) && !Ballistics.HasLineOfSight(eye, chest - across);
    }

    void EndCoverSearch()
    {
        searchRing = -1;
        if (bestCost == float.MaxValue)
        {
            // None: tried again in a moment, from where it is then. A place where an enemy sees it is no use either.
            if (atCover) cover = null;
            atCover = false;
            return;
        }
        if (HoldingAngle && !coverPost.HasValue) coverPost = transform.position;
        cover = bestPlace;
        coverLow = bestLow;
        atCover = false;
        if (FlatDistance(transform.position, bestPlace) > 0.4f && agent.isOnNavMesh) agent.SetDestination(bestPlace);
        CountCover();
    }

    // ----------------------------------------------------------------- for tests: -ds-bot-reloads new|old|watch

    /// <summary>"old": the bots reload as before 1.22.10 (to compare).</summary>
    public static bool ReloadInTheOpen;
    /// <summary>Writes down how the bots reload, and logs it every 30 seconds.</summary>
    public static bool CountReloads;
    /// <summary>"watch": the spectator's camera stays with a bot that hides, until its gun is loaded.</summary>
    public static bool WatchReloads;
    public static Combatant Watched { get; private set; }

    static int countReloads, countCovers, countLow, countDied;
    static float countTime, countSeen, countStanding, nextCountLog;
    float nextCount;
    bool counting;

    void CountCover()
    {
        if (!CountReloads) return;
        if (WatchReloads && (Watched == null || !Watched.IsAlive || !Watched.IsReloading)) Watched = Self;
        countCovers++;
        if (coverLow) countLow++;
        Debug.Log($"[Bots] {Self.DisplayName} reloads behind {(coverLow ? "low" : "high")} cover {FlatDistance(transform.position, cover.Value):0.0} m away" +
                  $"{(targetVisible ? ", an enemy in sight" : "")} at {cover.Value.x:0.0}, {cover.Value.y:0.0}, {cover.Value.z:0.0}");
    }

    // Ten times a second during a reload: could an enemy see it, and was it standing about?
    void CountExposure()
    {
        if (!CountReloads) return;
        if (Self.IsReloading && !counting) countReloads++;
        counting = Self.IsReloading;
        if (counting && Time.time >= nextCount)
        {
            nextCount = Time.time + 0.1f;
            bool visible = false;
            foreach (var other in GameManager.Instance.Combatants)
            {
                if (visible) break;
                if (!other.IsAlive || other.Team == Self.Team || Vector3.Distance(other.EyePosition, Self.ChestPosition) > 80f) continue;
                visible = Ballistics.CanSee(other.EyePosition, Self.HeadPosition) || Ballistics.CanSee(other.EyePosition, Self.ChestPosition);
            }
            countTime += 0.1f;
            if (visible) countSeen += 0.1f;
            if (still && Self.Height > 1.5f && !(atCover && !coverLow)) countStanding += 0.1f;
        }
        if (Time.time < nextCountLog) return;
        nextCountLog = Time.time + 30f;
        if (countTime > 0f)
            Debug.Log($"[Bots] Reloads so far ({(ReloadInTheOpen ? "old" : "new")}): {countReloads}, to cover {countCovers} (low {countLow}); " +
                      $"{countTime:0} s, in an enemy's sight {countSeen / countTime:P0}, standing still in the open {countStanding / countTime:P0}; {countDied} died reloading");
    }

    void CountDeath()
    {
        if (counting) countDied++;
        counting = false;
    }
}
