using System;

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
}
