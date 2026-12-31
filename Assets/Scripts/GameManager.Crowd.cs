using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Matches without the player limit (only an admin's: <see cref="PlayerLimitOff"/>). A team is as big as the number typed,
/// whatever that is: since 1.22.18 nothing here has a most any more (1.22.17: 99).
///
/// Making a bot takes some milliseconds, so a match starts with as many of them as are made in a moment, and the rest come in
/// while it runs, some in every frame, whenever they can play at once: in the warm-up (which waits for them all), in the time to
/// hide and in a Deathmatch; before any other round the next ones are made. Only the computer itself has a limit: with frames
/// that take seconds nobody would get back to the menu any more, so from then on no more come, and a message says how many are
/// there (<see cref="NoMoreRoom"/>).
///
/// What else goes easier on the computer with so many of them is where it happens, and asks <see cref="Crowded"/>.
/// </summary>
public partial class GameManager
{
    const float FirstMoment = 1.5f;       // seconds a match may take to start ...
    // ... and no more of them than this: its first frames show what the computer can do.
    int FirstBots => ServerMode || Application.isMobilePlatform ? 400 : 2000;
    const float BeforeRound = 0.5f;       // seconds before any other round for making more
    const float ComingShare = 0.35f;      // how much of every frame goes to those still to come
    const float SlowestFrame = 1f;        // seconds: that slow three times in a row, and there is no more room ...
    const float SlowestServerFrame = 0.4f;   // ... on the game server, which other people's rooms share

    int terroristsToCome, swatToCome;
    Queue<string> terroristNamesLeft, swatNamesLeft;
    int slowFrames;

    /// <summary>How many bots of this match are still to be made (0 on a guest's computer: the host makes them).</summary>
    public int StillToCome => terroristsToCome + swatToCome;

    /// <summary>More players than any match with the limit has: some things are then done less often, or only near the camera.</summary>
    public bool Crowded => Combatants.Count > 4 * MaxPerTeam;

    /// <summary>How long until a bot does something again that it does every so many `seconds`: as long as that, but with more
    /// than 200 players less often (up to 8 times), and not all of them in the same frame.</summary>
    public float Seldom(float seconds) =>
        Combatants.Count <= 200 ? seconds : seconds * Mathf.Min(Combatants.Count / 150f, 8f) * Random.Range(0.8f, 1.2f);

    // Bots fill the rest of each team (`terrorists` and `swat` people are in them already).
    void CallBots(int terrorists, int swat)
    {
        terroristNamesLeft = new Queue<string>(Shuffled(TerroristNames));
        swatNamesLeft = new Queue<string>(Shuffled(SwatNames));
        terroristsToCome = Mathf.Max(0, TerroristCount - terrorists);
        swatToCome = Mathf.Max(0, SwatCount - swat);
        slowFrames = 0;
        LetCome(FirstMoment, FirstBots);
        if (StillToCome > 0) Debug.Log($"[Crowd] {Combatants.Count} players are there, {StillToCome} are still to come");
    }

    void ForgetBotsToCome() => terroristsToCome = swatToCome = 0;

    // How many more may come at once: a part of those who are there, so that there are never far too many when the frames
    // get too slow.
    int Few => 20 + Combatants.Count / 20;

    // Makes some of them, for so many seconds (one at least) and `most` at most; `join`: into what is going on now.
    void LetCome(float seconds, int most, bool join = false)
    {
        if (StillToCome == 0) return;
        float until = Time.realtimeSinceStartup + seconds;
        do
        {
            if (Net.IsHost && nextNetId > 65000)   // their numbers have two bytes in the packets
            {
                NoMoreRoom("a network game has no more numbers for them");
                return;
            }
            // The team that has the smaller part of its bots yet.
            bool terrorist = swatToCome == 0 || terroristsToCome > 0 && (double)terroristsToCome / TerroristCount >= (double)swatToCome / SwatCount;
            var bot = terrorist ? SpawnBot(Team.Terrorists, BotName(terroristNamesLeft, TerroristNames, TerroristCount - terroristsToCome))
                                : SpawnBot(Team.Swat, BotName(swatNamesLeft, SwatNames, SwatCount - swatToCome));
            if (terrorist) terroristsToCome--; else swatToCome--;
            if (join) JoinIn(bot);
        } while (StillToCome > 0 && --most > 0 && Time.realtimeSinceStartup < until);
    }

    // Every frame of a match on the computer that runs it.
    void LetMoreCome()
    {
        if (StillToCome == 0) return;
        slowFrames = Time.unscaledDeltaTime > (ServerMode ? SlowestServerFrame : SlowestFrame) ? slowFrames + 1 : 0;
        if (slowFrames >= 3)
        {
            NoMoreRoom("its frames take too long");
            return;
        }
        if (State != MatchState.Live || !(Warmup || Hiding || Mode == GameMode.Deathmatch)) return;
        LetCome(Mathf.Clamp(Time.unscaledDeltaTime * ComingShare, 0.004f, 0.5f), Few, join: true);
        if (StillToCome > 0) return;
        PlayerTactics.Instance.AssignStyles(bots);
        Debug.Log($"[Crowd] Everyone is there: {TerroristCount} against {SwatCount}");
    }

    // The computer has reached its own limit (or its memory is full): the match goes on with those who are there.
    void NoMoreRoom(string why)
    {
        if (StillToCome == 0) return;
        ForgetBotsToCome();
        ShowMessage($"{(ServerMode ? "THE SERVER" : "THIS COMPUTER")} CANNOT TAKE MORE: {Combatants.Count} PLAYERS", 6f);
        Debug.Log($"[Crowd] No more bots come ({why}): {Combatants.FindAll(c => c.Team == Team.Terrorists).Count} against {Combatants.FindAll(c => c.Team == Team.Swat).Count} are there, {TerroristCount} against {SwatCount} were wanted");
    }

    void OnLowMemory() => NoMoreRoom("the memory is full");   // (phones say so)

    void JoinIn(BotController bot)
    {
        var c = bot.Self;
        bool terrorist = c.Team == Team.Terrorists;
        c.Money = startMoney;
        if (Mode == GameMode.HideAndSeek)
        {
            c.Money = 0;   // their points
            PutInRound(c, false, StartPlace(Map.TerroristSpawns, startsTaken.Count, Map.TerroristBuyZone));
            var seeker = Seeker;
            bot.StartHiding(seeker != null ? seeker.transform.position : Map.SwatSpawns[0]);
        }
        else if (Mode == GameMode.Deathmatch)
        {
            Vector3 place = PlaceToComeBack(c);
            BackToLife(c, place, OpenYaw(place), false);
        }
        else RespawnForWarmup(c, terrorist ? StartPlace(Map.TerroristSpawns, startsTaken.Count / 2, Map.TerroristBuyZone)
                                           : StartPlace(Map.SwatSpawns, startsTaken.Count / 2, Map.SwatBuyZone));
    }

    // Players by their number (FindByNetId): looking through the whole list takes too long with so many of them.
    readonly Dictionary<int, Combatant> byNumber = new Dictionary<int, Combatant>();

    Combatant FindInCrowd(int netId)
    {
        if (byNumber.TryGetValue(netId, out var known) && known != null && known.NetId == netId && byNumber.Count == Combatants.Count) return known;
        byNumber.Clear();
        foreach (var c in Combatants) byNumber[c.NetId] = c;
        return byNumber.TryGetValue(netId, out var found) ? found : null;
    }
}
