using UnityEngine;

/// <summary>
/// Bots and windows (since 1.22.16). They see through a window, but do not shoot (nor throw) through one, whether it has glass or
/// boards in it, stands open or is empty (<see cref="Ballistics.WindowBetween"/>). Someone they see behind one they go after another
/// way, or watch from their post; Terrorists on their way to a site carry on together. Shot at through one, they first get out of
/// that line, behind the nearest cover, and come after them then. People shoot through windows as they like.
/// </summary>
public partial class BotController
{
    Combatant behindWindow;                       // whom it saw behind a window, or who shot at it through one ...
    float behindWindowAt = -99f;                  // ... and when it last saw them there
    float duckUntil = -99f, nextDuck = -99f;      // hides from them until then; not again before
    bool ducking;

    /// <summary>How long it runs after someone it no longer sees: longer round to whoever it saw behind a window.</summary>
    float ChaseFor => target == behindWindow && lastSeenTime <= behindWindowAt ? 10f : 5f;

    /// <summary>At its post with someone behind a window in sight: it does not leave it for them.</summary>
    bool WatchesWindow => Time.time - behindWindowAt < 8f;

    /// <summary>Tests: it saw someone behind a window a moment ago; hides from someone who shot at it through one.</summary>
    internal bool KnowsBehindWindow => Time.time - behindWindowAt < 0.3f;
    internal bool Ducks => ducking;
    /// <summary>Tests: on its way to somewhere, rather than at its post.</summary>
    internal void WalkTo(Vector3 place) => Plan(new System.Collections.Generic.List<Vector3> { place }, place, Time.time);

    void ForgetWindow()
    {
        behindWindow = null;
        behindWindowAt = duckUntil = nextDuck = -99f;
        ducking = false;
    }

    // Scan: nobody it could shoot at, but someone behind a window.
    void NoticeBehindWindow(Combatant enemy)
    {
        var gm = GameManager.Instance;
        behindWindow = enemy;
        behindWindowAt = enemySeenAt = Time.time;
        EndGunHunt();
        // The bomb goes first: SWAT to it once it is planted, Terrorists to their site and round it, not one by one after someone.
        if (gm.Mode == GameMode.Bomb && (BombIsUrgent() || Self.Team == Team.Terrorists)) return;
        alertPosition = enemy.transform.position;
        alertUntil = Time.time + 8f;
        if (HoldingAngle && gm.Mode != GameMode.HideAndSeek) return;   // it watches them from there (Investigate)
        // After them, by the way there is (Chase).
        target = enemy;
        lastSeenPosition = enemy.transform.position;
        lastSeenTime = Time.time;
    }

    // Hurt, with nobody in sight to shoot at.
    void ShotThroughWindow(Combatant attacker)
    {
        if (Time.time < nextDuck || !Ballistics.WindowBetween(attacker.EyePosition, Self.ChestPosition)) return;
        behindWindow = attacker;
        behindWindowAt = Time.time;
        duckUntil = Time.time + Random.Range(2.2f, 3.6f);
        nextDuck = duckUntil + Random.Range(6f, 10f);   // then it keeps coming
    }

    /// <summary>Someone shoots at it through a window: out of their sight for a moment, as for a reload. False when there is
    /// something else to do (or nothing to hide behind).</summary>
    bool DuckFromWindow()
    {
        bool hides = Time.time < duckUntil && !targetVisible && !Self.IsReloading && !(Self.Team == Team.Swat && BombIsUrgent());
        if (hides && !ducking)
        {
            ducking = true;
            atCover = fromPost = false;
            cover = coverPost = null;
            searchRing = -1;
            nextCoverSearch = 0f;
            hidingSince = Time.time;
            coverCrouch = Random.value < 0.6f;
        }
        if (hides)
        {
            Hide(false, duckUntil - Time.time);
            if (cover.HasValue || searchRing >= 0) return true;
            hides = false;   // nothing near enough: at them, then
        }
        if (!ducking) return false;

        ducking = atCover = false;
        cover = coverPost = null;
        searchRing = -1;
        duckUntil = -99f;
        waypointDeadline += Time.time - hidingSince;
        if (targetVisible || behindWindow == null || !behindWindow.IsAlive) return false;
        target = behindWindow;
        lastSeenPosition = alertPosition;
        lastSeenTime = behindWindowAt = Time.time;
        return false;
    }
}
