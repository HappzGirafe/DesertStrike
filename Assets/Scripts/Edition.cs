using System;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Which Low Strike this is: the whole game, or the demo. The demo (DesertStrikeSetup.BuildWindowsDemo and
/// BuildAndroidDemo compile it with LOWSTRIKE_DEMO, and leave the other maps out) has only Dune: matches against bots
/// and LAN games, and nothing online (no online rooms, accounts, Tokens, inventory or cases). -ds-demo makes the whole
/// game act as the demo for a run (tests).
/// </summary>
public static class Edition
{
#if LOWSTRIKE_DEMO
    public static readonly bool Demo = true;
#else
    public static readonly bool Demo = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-demo") >= 0;
#endif

    /// <summary>"Low Strike Demo" or "Low Strike": the window's and the systems' name for it.</summary>
    public static string Title => Demo ? "Low Strike Demo" : "Low Strike";

    /// <summary>This build's number: the online server goes by it (X-Game-Version) to know which maps, modes and boxes the game
    /// has. Players see Application.version, which can be another: the 1.22.19 beta came out as 1.22.10.</summary>
    public const string Build = "1.22.19";

    static readonly Regex Number = new Regex(@"(?<![\d.])\d+\.\d+\.\d+(?!\.?\d)");

    /// <summary>A text that names builds ("it needs Low Strike 1.22.18 or newer") as players know them: the numbers between the
    /// name this build came out with and its own become that name.</summary>
    public static string Named(string text) => string.IsNullOrEmpty(text) ? text : Number.Replace(text, found =>
        OnlineClient.IsNewer(found.Value, Application.version) && !OnlineClient.IsNewer(found.Value, Build) ? Application.version : found.Value);
}
