using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

/// <summary>
/// Multiplayer over UDP: LAN games, and online rooms.
///
/// The host runs the whole match (bots, rounds, money, damage, the bomb) and sends every client a
/// snapshot ~30 times a second plus short events (shots, impacts, rockets) as they happen. A client
/// moves its own player, sends its position, shots and actions (reload, buy, plant...), and shows
/// everyone else from the snapshots. Hosts announce themselves on the local network every second,
/// so clients on the same WiFi can find them without typing an IP address.
///
/// Online (<see cref="OnlineHost"/>): the host is a game server on the owner's PC, reached through a playit.gg UDP
/// tunnel at a name and port the online API hands out. Its Hello must carry a ticket from that API
/// (<see cref="JoinTicket"/>), which sets the player's account and nickname; the host checks every move and shot
/// (see <see cref="RemotePlayerController"/>), limits how many packets each player sends, and keeps a dropped
/// player's place for a minute so they can come back.
///
/// Skins travel too: every gun's skin is in the snapshot, and a game that does not have a skin someone shows gets it
/// from the others' games (see NetSession.Skins.cs). So do stickers, without a new protocol version: at the end of
/// Hello, and in a message of their own that older games ignore (see NetSession.Stickers.cs).
/// </summary>
public partial class NetSession : MonoBehaviour
{
    public const int GamePort = 27015;
    public const int DiscoveryPort = 27016;
    // 2: the map is part of the lobby and of every snapshot; 3: selling guns; 4: the Uzi; 5: online rooms (a ticket in
    // Hello, spectators, Reject); 6: a walled-off bombsite in small matches; 7: guns on the ground; 8: every gun's
    // skin, and skins sent to the games that do not have them; 9: the Bone map, Dune made in Blender, maps' own
    // closed versions (both games must have the same maps); 10: Dune and Bone remade smaller, Bone with one bombsite;
    // 11: admins' cheats in online rooms (NetAction.Cheats, the ticket's admin mark); 12: cheats for everyone
    const int ProtocolVersion = 12;
    public static int Protocol => ProtocolVersion;
    const string BeaconTag = "DSTRIKE";
    const float SnapshotInterval = 1f / 30f;   // ... with up to 40 players; more of them (an admin's match): SnapshotEvery
    const float InputInterval = 1f / 60f;
    const float Timeout = 8f;
    const float AwayTime = 60f;          // online: a player whose connection dropped keeps their place this long
    const int MaxPacket = 1400;          // bytes; anything bigger is not a Low Strike packet
    const float PacketRate = 200f;       // packets a second a client may send (60 moves, 50 voice frames, shots...)
    const float PacketBurst = 120f;
    int MaxPeers => Mathf.Clamp(gm.TerroristCount + gm.SwatCount + 4, 14, 56);   // everyone who plays and four watching (until 1.22.17 always 14)

    // SkinWant and SkinChunk go both ways (a client asks the host for a skin; the host asks a client for one).
    // Stickers (108, 1.23): every gun's stickers, from the host to the games whose Hello brought theirs; older games
    // ignore a message they do not know.
    // Extras (109, 1.22.11): grenades and the game modes, the same way (see NetSession.Extras.cs).
    // Part (110, 1.22.17): a piece of a packet bigger than MaxPacket (see NetSession.Parts.cs).
    // Crowd (111, 1.22.18): some of the players of a match with more than 99 in a team (see NetSession.Crowd.cs).
    enum Msg : byte { Hello = 1, Input, Fire, Action, Bye, Voice, SkinWant, SkinChunk, Welcome = 101, Lobby, Snapshot, Events, Ended, VoiceRelay, Reject, Stickers, Extras, Part, Crowd }
    enum Ev : byte { Fire = 1, Tracer, Impact, Blood, Rocket, HitMarker }

    public enum Mode { Off, Host, Client }

    /// <summary>A client, as the host sees it.</summary>
    public class Peer
    {
        public IPEndPoint EndPoint;
        public string Name;
        public Team Team;
        public bool Spectator;          // watches without a player (online rooms)
        public string AccountId;        // online: the account its ticket was for; null in LAN games
        public bool IsAdmin;            // may use Cheats: online, its ticket says so; LAN, its pass was checked online
        internal string LanPassChecked; // LAN: the pass its Hello brought, once asked about
        public Dictionary<string, string> SkinChoices;
        internal byte CharacterChoices;
        public string CharacterSkinFor(Team team) => NetCharacterSkin.FromChoices(CharacterChoices, team);
        public Dictionary<string, string> StickerChoices;   // weapon id -> stickers ("AB_C"), from its Hello (WeaponStickers)
        internal string StickerTail;    // the sticker text its Hello brought, as it came (compared before decoding)
        internal bool KnowsStickers;    // its Hello brought stickers: its game reads Msg.Stickers
        internal bool StickersLogged;   // a change of its stickers in the lobby was logged once already
        internal int Extras;            // what its game knows of NetSession.Extras: 1 grenades and the game modes (1.22.11), 2 the plain grenade too, 3 small hiders, 4 the owner's Street, 5 packets in pieces, 6 any number of players and the bigger Street
        internal bool KnowsExtras => Extras >= 1;
        internal bool KnowsParts => Extras >= 5;
        public float LastHeard;
        public float AwaySince = -1f;   // online: when its connection dropped (its player waits for it)
        public RemotePlayerController Player;
        internal float Tokens = PacketBurst, TokensAt;
        internal float SkinTokens = SkinChunkBurst, SkinTokensAt;   // skin pieces the host may send it
        internal int CrowdTurn;         // with very many players: whose turn it was last to be sent to it (NetSession.Crowd)
        internal bool Played;           // host: in the match from its start, back in it, or it has sent a move (else no bot plays on for it)
        public bool Away => AwaySince >= 0f;
    }

    /// <summary>A game found on the local network.</summary>
    public class FoundHost
    {
        public IPAddress Address;
        public string Name;
        public int Players;
        public bool InMatch;
        public float LastSeen;
        public string MapId;   // the host's map (null from a game before 1.22.5, whose beacon does not say)
    }

    public Mode Role { get; private set; }
    public bool IsHost => Role == Mode.Host;
    public bool IsClient => Role == Mode.Client;
    public bool Connected { get; private set; }
    public string Status { get; private set; } = "";
    public string HostName { get; set; } = "";

    // Online game host (-ds-server): players need a ticket to this room, from an account the room lists.
    public bool OnlineHost { get; private set; }
    public string RoomId;
    public HashSet<string> AllowedAccounts = new HashSet<string>();
    string joinSecret;
    readonly Dictionary<string, long> usedTickets = new Dictionary<string, long>();   // nonce -> expiry: each ticket works once
    float helloTokens = 50f, helloTokensAt;

    // Online player: the ticket sent with every Hello, and how the last game ended.
    string ticket;
    public bool OnlineClient => !string.IsNullOrEmpty(ticket);
    string lanPassSent;   // LAN: the admin's pass the host has had in a Hello
    public bool PreferSpectator;              // online rooms: watch instead of playing
    public float PingMs { get; private set; } = -1f;
    public string RoomSlot { get; private set; }   // online: the game server (room-1, room-2...) this player's ticket is for
    public bool LastEndWasDrop { get; private set; }   // the connection was lost (not: left, kicked or the room closed)
    string hostLabel = "";
    System.Threading.Tasks.Task<IPAddress[]> resolving;
    string resolvingHost;
    int resolvingPort;
    public string LobbySettings { get; private set; } = "";
    /// <summary>A guest: the host's bots' difficulty, which a match's Tokens are paid by (hosts before 1.22.5 do not say).</summary>
    public BotDifficulty? HostDifficulty { get; private set; }
    public int MyNetId { get; private set; }
    public string PlayerName = "Player";
    public Team PreferredTeam = Team.Terrorists;
    public readonly List<Peer> Peers = new List<Peer>();
    public readonly List<FoundHost> FoundHosts = new List<FoundHost>();
    public readonly List<string> LobbyPlayers = new List<string>();

    GameManager gm;
    UdpClient socket;
    UdpClient discovery;
    WebLink web;              // the browser version (WebGL): its link to an online room, in place of the socket
    IPEndPoint hostEndPoint;
    readonly List<IPEndPoint> beaconTargets = new List<IPEndPoint>();
    float lastHeardFromHost, connectStarted, nextHello, nextInput, nextBeacon, nextSnapshot, nextLobby;
    readonly MemoryStream events = new MemoryStream();
    BinaryWriter eventWriter;
    int eventCount;

    bool Recording => IsHost && Peers.Count > 0;

    void Awake()
    {
        gm = GetComponent<GameManager>();
        eventWriter = new BinaryWriter(events);
    }

    void OnApplicationQuit()
    {
        Stop();
        StopDiscovery();
    }

    // ----------------------------------------------------------------- starting and stopping

    /// <summary>Hosts a game. <paramref name="online"/>: an online game host (-ds-server), which only lets in players
    /// with a ticket signed with <paramref name="secret"/> and does not announce itself on the LAN.</summary>
    public bool StartHost(int port = GamePort, bool online = false, string secret = null)
    {
        Stop();
        if (WebLink.Available)
        {
            Status = "A browser cannot host a game: download Low Strike for that.";
            return false;
        }
        try
        {
            // An online game host is reached only through the playit agent on the same PC: it listens on this PC's
            // own address (127.0.0.1), not on the network, so Windows' firewall has nothing to ask about it.
            socket = OpenSocket(port, loopbackOnly: online);
        }
        catch (Exception e)
        {
            Status = "Could not start hosting: " + e.Message;
            return false;
        }
        Role = Mode.Host;
        Application.runInBackground = true;   // keep the game running for the others when this window is not in front
        HostName = PlayerName;
        Status = "";
        OnlineHost = online;
        joinSecret = secret;
        usedTickets.Clear();
        beaconTargets.Clear();
        if (!online)
        {
            beaconTargets.Add(new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
            foreach (var (address, mask) in LocalIPv4())
                if (mask != null) beaconTargets.Add(new IPEndPoint(BroadcastAddress(address, mask), DiscoveryPort));
        }
        Debug.Log(online ? $"[Net] Online game host on UDP port {port}" : $"[Net] Hosting on port {port} ({string.Join(", ", LocalAddresses())})");
        return true;
    }

    /// <summary>Joins a LAN game by what the player typed: an IP address ("192.168.1.20"), or an address or name with
    /// a port ("192.168.1.20:27015", "example.com:12345").</summary>
    public void Join(string address)
    {
        address = (address ?? "").Trim();
        string host = address;
        int port = GamePort;
        int colon = address.LastIndexOf(':');
        if (colon > 0 && address.IndexOf(':') == colon)   // one colon: a port (an IPv6 address has several)
        {
            if (!int.TryParse(address.Substring(colon + 1), out port) || port < 1 || port > 65535)
            {
                Status = "The port after ':' must be a number from 1 to 65535.";
                return;
            }
            host = address.Substring(0, colon);
        }
        if (host.Length == 0 || host.Contains(" "))
        {
            Status = "That is not an IP address (it looks like 192.168.1.20).";
            return;
        }
        Join(host, port);
    }

    /// <summary>Joins the game at an IP address or a name (looked up without stopping the game) and a port. An
    /// online room's <paramref name="joinTicket"/> goes with every Hello.</summary>
    public void Join(string host, int port, string joinTicket = null)
    {
        Stop();
        ticket = joinTicket;
        RoomSlot = JoinTicket.SlotOf(joinTicket);
        lanPassSent = null;
        LastEndWasDrop = false;
        PingMs = -1f;
        if (WebLink.Available)
        {
            ConnectWeb(port);
            return;
        }
        if (IPAddress.TryParse(host, out var ip))
        {
            Connect(new IPEndPoint(ip, port), host);
            return;
        }
        Role = Mode.Client;
        Application.runInBackground = true;
        Connected = false;
        resolvingHost = host;
        resolvingPort = port;
        connectStarted = Time.unscaledTime;
        Status = OnlineClient ? "Connecting to the game server..." : $"Looking up {host}...";
        try
        {
            resolving = Dns.GetHostAddressesAsync(host);
        }
        catch (Exception e)
        {
            resolving = null;
            Fail($"Could not look up {host}: {e.Message}");
        }
    }

    public void Join(IPAddress address)
    {
        Stop();
        ticket = null;
        RoomSlot = null;
        LastEndWasDrop = false;
        PingMs = -1f;
        Connect(new IPEndPoint(address, GamePort), address.ToString());
    }

    void Connect(IPEndPoint target, string label)
    {
        try
        {
            socket = OpenSocket(0);
        }
        catch (Exception e)
        {
            Fail("Could not open the network: " + e.Message);
            return;
        }
        Role = Mode.Client;
        Application.runInBackground = true;
        Connected = false;
        hostEndPoint = target;
        hostLabel = label;
        connectStarted = lastHeardFromHost = Time.unscaledTime;
        nextHello = 0f;
        Status = OnlineClient ? "Connecting to the game server..." : $"Connecting to {label}...";
        Debug.Log(label == target.Address.ToString() ? $"[Net] Joining {label}:{target.Port}" : $"[Net] Joining {label} ({target})");
    }

    // The browser version: an online room through the online server (online-server/webrooms.py), which passes the
    // packets on to the room's game host. A LAN game cannot be joined from a browser.
    void ConnectWeb(int port)
    {
        string api = gm.Online != null ? gm.Online.ApiUrl : null;
        if (!OnlineClient || string.IsNullOrEmpty(api) || string.IsNullOrEmpty(RoomSlot))
        {
            Fail("LAN games need the downloaded game: a browser cannot reach other computers on the network.");
            return;
        }
        string url = (api.StartsWith("https://") ? "wss://" + api.Substring(8) : "ws://" + api.Substring(api.IndexOf("://") + 3)).TrimEnd('/')
                     + "/rooms/ws/" + Uri.EscapeDataString(RoomSlot);
        web = new WebLink(url);
        Role = Mode.Client;
        Connected = false;
        hostEndPoint = new IPEndPoint(IPAddress.Loopback, port);   // stands for the game host: everything comes through the link
        hostLabel = "the game server";
        connectStarted = lastHeardFromHost = Time.unscaledTime;
        nextHello = 0f;
        Status = "Connecting to the game server...";
        Debug.Log($"[Net] Joining room {RoomSlot} through {url}");
    }

    // The name being looked up: once known, connect (IPv4, like the game's socket).
    void FinishResolving()
    {
        if (!resolving.IsCompleted)
        {
            if (Time.unscaledTime - connectStarted > 10f) Fail($"Looking up {resolvingHost} took too long. Check the internet connection.");
            return;
        }
        var task = resolving;
        resolving = null;
        IPAddress address = null;
        if (task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion)
            address = Array.Find(task.Result, a => a.AddressFamily == AddressFamily.InterNetwork);
        if (address == null)
        {
            Fail(task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion
                ? $"{resolvingHost} has no IPv4 address."
                : OnlineClient ? "Could not find the game server. Check the internet connection, or try again in a minute."
                : $"Could not find {resolvingHost}. Check the name and the internet connection.");
            return;
        }
        Connect(new IPEndPoint(address, resolvingPort), resolvingHost);
    }

    void Fail(string why)
    {
        Stop();
        Status = why;
        Debug.Log("[Net] " + why);
    }

    /// <summary>Leave or stop hosting (telling the other side).</summary>
    public void Stop()
    {
        if (socket != null)
        {
            if (IsHost)
                foreach (var peer in Peers) Send(new[] { (byte)Msg.Ended }, peer.EndPoint);
            else if (IsClient && hostEndPoint != null)
                Send(new[] { (byte)Msg.Bye }, hostEndPoint);
            socket.Close();
            socket = null;
        }
        if (web != null)
        {
            if (IsClient && hostEndPoint != null) Send(new[] { (byte)Msg.Bye }, hostEndPoint);
            web.Close();
            web = null;
        }
        Role = Mode.Off;
        Application.runInBackground = false;  // alone, the game pauses in the background (saves battery)
        Connected = false;
        resolving = null;
        hostEndPoint = null;
        OnlineHost = false;
        RoomId = null;
        AllowedAccounts.Clear();
        Peers.Clear();
        LobbyPlayers.Clear();
        HostDifficulty = null;
        MyNetId = 0;
        events.SetLength(0);
        eventCount = 0;
        StopSkinSharing();
        StopStickerSharing();
        StopExtras();
        ForgetParts();
        ForgetCrowd();
        // An old "Connecting to..." or "No answer from..." would hide the reason for leaving (GameManager.MenuNotice);
        // whatever stops with a problem of its own (Fail, the joining timeout, StartHost) says it after this.
        Status = "";
    }

    /// <summary>Forgets an old problem with joining or hosting, so a newer message in the menu shows instead.</summary>
    public void ClearStatus()
    {
        if (Role == Mode.Off) Status = "";
    }

    public void StartDiscovery()
    {
        if (discovery != null || WebLink.Available) return;   // a browser cannot search the network
        try
        {
            discovery = new UdpClient();
            discovery.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            discovery.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
        }
        catch (Exception e)
        {
            Status = "Could not search the network: " + e.Message;
            discovery?.Close();
            discovery = null;
        }
    }

    public void StopDiscovery()
    {
        discovery?.Close();
        discovery = null;
        FoundHosts.Clear();
    }

    /// <summary>This PC's addresses on the local network (to type into the other PC).</summary>
    public static List<string> LocalAddresses()
    {
        var list = new List<string>();
        foreach (var (address, _) in LocalIPv4()) list.Add(address.ToString());
        return list;
    }

    internal static List<(IPAddress address, IPAddress mask)> LocalIPv4()
    {
        var result = new List<(IPAddress, IPAddress)>();
        try
        {
            foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var unicast in network.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    IPAddress mask = null;
                    try { mask = unicast.IPv4Mask; } catch (Exception) { }
                    result.Add((unicast.Address, mask));
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Net] Could not list network addresses: " + e.Message);
        }
        return result;
    }

    internal static IPAddress BroadcastAddress(IPAddress address, IPAddress mask)
    {
        byte[] ip = address.GetAddressBytes(), bits = mask.GetAddressBytes(), broadcast = new byte[4];
        for (int i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~bits[i]);
        return new IPAddress(broadcast);
    }

    static UdpClient OpenSocket(int port, bool loopbackOnly = false)
    {
        var client = loopbackOnly ? new UdpClient(new IPEndPoint(IPAddress.Loopback, port)) : new UdpClient(port);
        client.EnableBroadcast = true;
        // Windows reports "connection reset" on a UDP socket after a packet bounced off a closed port; ignore that.
        try { client.Client.IOControl(-1744830452, new byte[] { 0 }, null); } catch (Exception) { }
        return client;
    }

    // ----------------------------------------------------------------- receiving

    void Update()
    {
        ReadDiscovery();
        while (socket != null && socket.Available > 0)
        {
            IPEndPoint from = null;
            byte[] data;
            try
            {
                data = socket.Receive(ref from);
            }
            catch (SocketException)
            {
                break;
            }
            Handle(data, from);
        }
        if (web != null)
        {
            byte[] data;
            while (web != null && (data = web.Receive()) != null) Handle(data, hostEndPoint);
            if (web != null && web.State == WebLink.LinkState.Closed && Role == Mode.Client)
            {
                bool wasIn = Connected;
                Fail(wasIn ? "Lost the connection to the game server." : "The game server does not answer. It may be restarting: try again in a minute.");
                LastEndWasDrop = true;
                if (wasIn) gm.OnNetworkGameEnded(Status);
            }
        }
    }

    void Handle(byte[] data, IPEndPoint from)
    {
        if (data.Length == 0 || data.Length > MaxPacket) return;
        int start = IsHost ? ProxyHeaderLength(data) : 0;
        if (start < 0 || start >= data.Length) return;
        try
        {
            using (var reader = new BinaryReader(new MemoryStream(data, start, data.Length - start)))
            {
                if (IsHost) HostReceive(reader, from);
                else if (IsClient) ClientReceive(reader, from);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Net] Bad packet: " + e.Message);
        }
    }

    // playit.gg passes each player's packets on from its own local address (127.x.y.z), so players are told apart by
    // address and port as on a LAN. With its "Proxy Protocol" option on, every UDP packet also starts with a PROXY
    // protocol v2 header (the player's real address): skipped here, so the option does no harm.
    static readonly byte[] ProxySignature = { 0x0D, 0x0A, 0x0D, 0x0A, 0x00, 0x0D, 0x0A, 0x51, 0x55, 0x49, 0x54, 0x0A };

    static int ProxyHeaderLength(byte[] data)
    {
        if (data.Length < 16) return 0;
        for (int i = 0; i < ProxySignature.Length; i++)
            if (data[i] != ProxySignature[i]) return 0;
        int length = 16 + (data[14] << 8 | data[15]);
        return length <= data.Length ? length : -1;
    }

    void LateUpdate()
    {
        if (resolving != null) FinishResolving();
        if (IsHost) HostSend();
        else if (IsClient && hostEndPoint != null) ClientSend();
    }

    void ReadDiscovery()
    {
        if (discovery == null) return;
        try
        {
            while (discovery.Available > 0)
            {
                IPEndPoint from = null;
                string[] parts = Encoding.UTF8.GetString(discovery.Receive(ref from)).Split('|');
                if (parts.Length < 5 || parts[0] != BeaconTag || parts[1] != ProtocolVersion.ToString()) continue;
                var host = FoundHosts.Find(h => h.Address.Equals(from.Address));
                if (host == null)
                {
                    host = new FoundHost { Address = from.Address };
                    FoundHosts.Add(host);
                    Debug.Log($"[Net] Found game '{parts[2]}' at {from.Address}");
                }
                host.Name = parts[2];
                int.TryParse(parts[3], out host.Players);
                host.InMatch = parts[4] == "1";
                // Only a map this game knows: an older host with a '|' in its name shifts the parts, and then it is
                // left to the check made on joining (GameManager.UseHostMap).
                host.MapId = parts.Length > 5 && MapCatalog.Find(parts[5]) != null ? parts[5] : null;
                host.LastSeen = Time.unscaledTime;
            }
        }
        catch (SocketException)
        {
        }
        FoundHosts.RemoveAll(h => Time.unscaledTime - h.LastSeen > 4f);
    }

    // ----------------------------------------------------------------- host

    void HostReceive(BinaryReader reader, IPEndPoint from)
    {
        var msg = (Msg)reader.ReadByte();
        var peer = Peers.Find(p => p.EndPoint.Equals(from));
        if (peer != null && !TakeToken(peer)) return;   // sending far too much: the rest is dropped
        if (msg == Msg.Hello)
        {
            if (peer == null && !TakeHelloToken()) return;
            HostHello(reader, from, peer);
            return;
        }

        if (peer == null) return;
        peer.LastHeard = Time.unscaledTime;
        if (peer.Away)
        {
            peer.AwaySince = -1f;
            Debug.Log($"[Net] {peer.Name} is back");
            gm.HandBack(peer);
        }
        switch (msg)
        {
            case Msg.Input:
                peer.Played = true;
                int spawn = reader.ReadByte();
                Vector3 position = reader.ReadVector3();
                float yaw = reader.ReadSingle();
                float height = reader.ReadSingle();
                int flags = reader.ReadByte();
                if (peer.Player != null) peer.Player.ApplyInput(spawn, position, yaw, height, (flags & 1) != 0, (flags & 2) != 0);
                break;
            case Msg.Fire:
                Vector3 direction = reader.ReadVector3();
                float spread = reader.ReadSingle();
                if (peer.Player != null) peer.Player.HandleFire(direction, spread);
                break;
            case Msg.Action:
                var action = (NetAction)reader.ReadByte();
                int argument = reader.ReadInt32();
                if (peer.Player != null) peer.Player.HandleAction(action, argument);
                break;
            case Msg.Voice:
                {
                    ushort sequence = reader.ReadUInt16();
                    int offset = (int)reader.BaseStream.Position;
                    byte[] frame = ((MemoryStream)reader.BaseStream).ToArray();
                    VoiceChat.Instance?.Receive(peer.Name, frame, offset, frame.Length - offset);
                    // Pass it on to everyone else.
                    byte[] relay = VoicePacket(peer.Name, sequence, frame, offset, frame.Length - offset);
                    foreach (var other in Peers)
                        if (other != peer && !other.Away) Send(relay, other.EndPoint);
                }
                break;
            case Msg.SkinWant:
                HostSkinWant(reader, peer);
                break;
            case Msg.SkinChunk:
                ReceiveSkinChunk(reader, peer);
                break;
            case Msg.Bye:
                RemovePeer(peer, "left");
                break;
        }
    }

    void HostHello(BinaryReader reader, IPEndPoint from, Peer peer)
    {
        int version = reader.ReadInt32();
        if (version != ProtocolVersion)
        {
            Send(RejectPacket(version < ProtocolVersion
                ? "This game server runs a newer Low Strike. Update the game (download it from the website)."
                : "This game server runs an older Low Strike than yours."), from);
            Send(new[] { (byte)Msg.Ended }, from);   // games older than Reject leave on this
            return;
        }
        string name = CleanName(reader.ReadString());
        int side = reader.ReadByte();   // 0 Terrorists, 1 SWAT, 2 watching
        string skins = reader.ReadString();
        string ticketText = reader.ReadString();
        float sentAt = reader.ReadSingle();
        // 1.23: the player's stickers, after everything older hosts read (null: a game before stickers).
        string stickerTail = NoStickerNet ? null : ReadTrailingString(reader);
        // Send both sides because the room can assign the player a different team.
        byte characters = stickerTail != null && reader.BaseStream.Position < reader.BaseStream.Length ? reader.ReadByte() : (byte)0;
        // 1.22.11: whether its game knows grenades and the game modes (and which of them).
        int extras = !NoExtrasNet && stickerTail != null && reader.BaseStream.Position < reader.BaseStream.Length ? reader.ReadByte() : 0;
        var team = side == 1 ? Team.Swat : Team.Terrorists;
        bool spectator = side == 2;

        if (peer == null)
        {
            if (TooOldFor(extras) is string tooOld)
            {
                Send(RejectPacket(tooOld), from);
                return;
            }
            string accountId = null;
            bool admin = false;
            if (OnlineHost)
            {
                if (!JoinTicket.TryRead(ticketText, joinSecret, out var t))
                {
                    Send(RejectPacket("Your ticket to this room is not valid. Join the room again."), from);
                    return;
                }
                // Not for this room, or the room does not list them yet (the API's list comes every second): no
                // answer, so their game keeps asking until it gives up.
                if (RoomId == null || t.RoomId != RoomId || !AllowedAccounts.Contains(t.AccountId)) return;
                if (t.Expires < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                {
                    Send(RejectPacket("Your ticket to this room ran out. Join the room again."), from);
                    return;
                }
                if (usedTickets.ContainsKey(t.Nonce)) return;   // a copy of a ticket that was used already
                usedTickets[t.Nonce] = t.Expires;
                accountId = t.AccountId;
                admin = t.Admin;
                name = CleanName(t.Nick);
                spectator = t.Team == "spectator";
                team = t.Team == "swat" ? Team.Swat : Team.Terrorists;

                // Coming back (a new address after the connection dropped, or the game restarted): same place, same player.
                peer = Peers.Find(p => p.AccountId == accountId);
                if (peer != null)
                {
                    Debug.Log($"[Net] {peer.Name} is back (from {from})");
                    peer.EndPoint = from;
                    peer.AwaySince = -1f;
                    peer.IsAdmin = admin;
                    peer.CharacterChoices = characters;
                    peer.Extras = extras;
                    if (peer.Player != null) peer.Player.Self.ChooseCharacterSkin(peer.CharacterSkinFor(peer.Player.Self.Team));
                    if (gm.State == MatchState.Menu) SetSide(peer, spectator, team);
                    TakeStickers(peer, stickerTail, comingBack: true);   // its game may have restarted with others
                    gm.HandBack(peer);
                }
            }
            if (peer == null)
            {
                if (Peers.Count >= MaxPeers)
                {
                    Send(RejectPacket("This game is full."), from);
                    return;
                }
                if (OnlineHost && !spectator && !HasPlace(team, null))
                {
                    team = team == Team.Swat ? Team.Terrorists : Team.Swat;
                    spectator = !HasPlace(team, null);
                }
                peer = new Peer
                {
                    EndPoint = from, Name = UniqueName(name), Team = team, Spectator = spectator, AccountId = accountId,
                    IsAdmin = admin, SkinChoices = WeaponSkins.DecodeChoices(skins),
                    CharacterChoices = characters, Extras = extras,
                    StickerTail = stickerTail, StickerChoices = WeaponStickers.Decode(stickerTail), KnowsStickers = stickerTail != null,
                };
                Peers.Add(peer);
                Debug.Log($"[Net] {peer.Name} joined from {from} ({(spectator ? "watching" : TeamName(team))})");
                NewStickerPeer(peer);
                // Mid-match: their player again if a bot has been playing for them (they left before), else a new one.
                if (gm.State != MatchState.Menu && !peer.Spectator && !gm.HandBack(peer)) gm.AddRemotePlayer(peer, midRound: true);
            }
        }
        else if (gm.State == MatchState.Menu)
        {
            if (peer.Spectator != spectator || peer.Team != team) SetSide(peer, spectator, team);   // changed team in the lobby
            peer.CharacterChoices = characters;
            peer.Extras = extras;
            TakeStickers(peer, stickerTail, comingBack: false);   // (in a match the tail is not taken: see TakeStickers)
        }
        peer.LastHeard = Time.unscaledTime;
        peer.AwaySince = -1f;
        if (!OnlineHost && ticketText.Length > 0 && ticketText.Length <= 64 && peer.LanPassChecked != ticketText) CheckLanAdmin(peer, ticketText);
        Send(Packet(w =>
        {
            w.Write((byte)Msg.Welcome);
            w.Write(HostName);
            w.Write(sentAt);   // back to the player, who measures the ping with it
            // 1.22.5: the bots' difficulty (Tokens are paid by it), also for a guest who joins a match already running
            // and so never sees the lobby. Older guests stop reading before this.
            w.Write((byte)(1 + (int)gm.Difficulty));
        }), from);
    }

    // LAN: a guest's game may bring an admin's pass (online-server/admin.py). The online server says whether it is one;
    // only then does this host carry out the guest's cheats (RemotePlayerController). No internet here: no cheats.
    void CheckLanAdmin(Peer peer, string pass)
    {
        peer.LanPassChecked = pass;
        if (gm.Online == null) return;
        gm.Online.CheckLanPass(pass, (admin, nick) =>
        {
            peer.IsAdmin = admin;
            Debug.Log(admin ? $"[Net] {peer.Name} is the admin {nick} (LAN pass checked online): their cheats are carried out"
                            : $"[Net] {peer.Name} brought a LAN pass that is no admin's (or the online server could not be asked)");
        });
    }

    // A team change in the lobby; online, only into a team with a free place.
    void SetSide(Peer peer, bool spectator, Team team)
    {
        if (!spectator && OnlineHost && !HasPlace(team, peer)) return;
        if (peer.Spectator == spectator && peer.Team == team) return;
        peer.Spectator = spectator;
        peer.Team = team;
        Debug.Log($"[Net] {peer.Name} now {(spectator ? "watches" : "plays for " + TeamName(team))}");
    }

    bool HasPlace(Team team, Peer except) =>
        Peers.FindAll(p => p != except && !p.Spectator && p.Team == team).Count < gm.PlayersOn(team);

    // Each client may send PacketRate packets a second (PacketBurst at once); the rest is dropped.
    bool TakeToken(Peer peer)
    {
        float now = Time.unscaledTime;
        peer.Tokens = Mathf.Min(PacketBurst, peer.Tokens + (now - peer.TokensAt) * PacketRate);
        peer.TokensAt = now;
        if (peer.Tokens < 1f) return false;
        peer.Tokens -= 1f;
        return true;
    }

    // Hellos from unknown addresses: 50 a second at most (each checks a ticket).
    bool TakeHelloToken()
    {
        float now = Time.unscaledTime;
        helloTokens = Mathf.Min(50f, helloTokens + (now - helloTokensAt) * 50f);
        helloTokensAt = now;
        if (helloTokens < 1f) return false;
        helloTokens -= 1f;
        return true;
    }

    static byte[] RejectPacket(string reason) => Packet(w =>
    {
        w.Write((byte)Msg.Reject);
        w.Write(reason);
    });

    /// <summary>Sends a player away from the game (online: they left the room, or it closed).</summary>
    public void Kick(Peer peer, string reason)
    {
        Send(RejectPacket(reason), peer.EndPoint);
        RemovePeer(peer, "was sent away: " + reason);
    }

    void RemovePeer(Peer peer, string reason)
    {
        Peers.Remove(peer);
        gm.RemoveRemotePlayer(peer);
        Debug.Log($"[Net] {peer.Name} {reason}");
    }

    /// <summary>Online game host, back in the lobby after a match: players whose connection dropped are let go.</summary>
    public void ForgetAwayPlayers()
    {
        for (int i = Peers.Count - 1; i >= 0; i--)
            if (Peers[i].Away) RemovePeer(Peers[i], "did not come back");
    }

    void HostSend()
    {
        float now = Time.unscaledTime;
        for (int i = Peers.Count - 1; i >= 0; i--)
        {
            var peer = Peers[i];
            if (peer.Away)
            {
                if (now - peer.AwaySince > AwayTime) RemovePeer(peer, "did not come back");
            }
            else if (now - peer.LastHeard > Timeout)
            {
                // Online, during a match, their player stays a minute: their game may join again.
                if (peer.AccountId != null && gm.State != MatchState.Menu)
                {
                    peer.AwaySince = now;
                    Debug.Log($"[Net] {peer.Name} lost the connection; keeping their place for {AwayTime:0} s");
                    gm.StandIn(peer);   // a bot plays for them meanwhile
                }
                else RemovePeer(peer, "timed out");
            }
        }
        if (usedTickets.Count > 0 && Time.frameCount % 600 == 0)
        {
            long unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var nonce in new List<string>(usedTickets.Keys))
                if (usedTickets[nonce] < unix) usedTickets.Remove(nonce);
        }

        if (beaconTargets.Count > 0 && now >= nextBeacon)
        {
            nextBeacon = now + 1f;
            // The map last (games before 1.22.5 read the first five parts only): the demo only joins games on Dune.
            // The name without '|', which would shift the parts after it.
            byte[] beacon = Encoding.UTF8.GetBytes($"{BeaconTag}|{ProtocolVersion}|{(HostName ?? "").Replace("|", "/")}|{Peers.Count + 1}|{(gm.State == MatchState.Menu ? 0 : 1)}|{gm.Map.Id}");
            foreach (var target in beaconTargets) Send(beacon, target);
        }

        if (gm.State == MatchState.Menu)
        {
            if (now >= nextLobby)
            {
                nextLobby = now + 0.5f;
                SendLobby();
            }
        }
        else SendExtrasIfDue();   // before the snapshot, whose grenades in the hands it explains
        if (gm.State != MatchState.Menu && now >= nextSnapshot)
        {
            nextSnapshot = now + SnapshotEvery;
            SendSnapshots();
        }
        FlushEvents();
        UpdateSkinSharing();
        SendStickersIfDue();
    }

    void SendLobby()
    {
        var names = new List<string>();
        if (gm.Side != PlayerSide.Spectate)
            names.Add($"{HostName}  ({TeamName(gm.Side == PlayerSide.Terrorists ? Team.Terrorists : Team.Swat)}, host)");
        foreach (var peer in Peers) names.Add($"{peer.Name}  ({(peer.Spectator ? "watching" : TeamName(peer.Team))})");
        byte[] data = Packet(w =>
        {
            w.Write((byte)Msg.Lobby);
            w.Write(HostName);
            w.Write(gm.MatchDescription());
            w.Write(gm.Map.Id);
            w.Write((byte)names.Count);
            foreach (var name in names) w.Write(name);
            // 1.22.5: the bots' difficulty, so a guest is paid its Tokens by it (older guests stop reading before this).
            w.Write((byte)(1 + (int)gm.Difficulty));
        });
        foreach (var peer in Peers)
            if (!peer.Away) SendBig(data, peer);
    }

    void SendSnapshots()
    {
        if (Peers.Count == 0) return;
        bool crowd = CrowdMatch;
        var skins = new SkinTable();
        foreach (var d in gm.Drops.Items) skins.Add(d.Skin);
        if (!crowd) foreach (var c in gm.Combatants)
            foreach (var weapon in new[] { c.Primary, c.Secondary, c.Knife })
                if (weapon != null) skins.Add(WeaponSkins.IdOf(c, weapon));
        byte[] body = Packet(w =>
        {
            WriteMatch(w);
            WriteBomb(w);
            skins.Write(w);
            gm.Drops.Write(w, skins);
            if (crowd) WriteNumbers(w); else WriteCombatants(w, skins);
            WriteKillFeed(w);
            WriteMode(w);   // 1.22.11; older games stop reading before it
        });
        foreach (var peer in Peers)
        {
            if (peer.Away) continue;
            var me = peer.Player != null ? peer.Player.Self : null;
            SendBig(Packet(w =>
            {
                w.Write((byte)Msg.Snapshot);
                w.Write((ushort)(me != null ? me.NetId : 0));
                w.Write(me != null ? me.LastResupply ?? "" : "");
                w.Write(body);
            }), peer);
        }
        if (crowd) SendCrowd();
    }

    void WriteMatch(BinaryWriter w)
    {
        w.Write((byte)gm.State);
        w.Write((byte)gm.Round);
        w.Write((byte)gm.TerroristWins);
        w.Write((byte)gm.SwatWins);
        w.Write((byte)gm.RoundsToWin);
        w.Write(gm.StateEndsAt - Time.time);
        w.Write(gm.BuyTimeLeft);
        w.Write(gm.Banner ?? "");
        w.Write((sbyte)(gm.LastWinner.HasValue ? (int)gm.LastWinner.Value : -1));
        w.Write(gm.FriendlyFire);
        w.Write(gm.Message ?? "");
        w.Write(gm.MessageUntil - Time.time);
        w.Write(gm.Map.Id);
        w.Write(gm.Map.ClosedSite ?? "");
        w.Write(gm.Warmup);
        w.Write(gm.CheatsForEveryone);
    }

    void WriteBomb(BinaryWriter w)
    {
        var bomb = gm.Bomb;
        w.Write((byte)bomb.State);
        w.Write((ushort)(bomb.Carrier != null ? bomb.Carrier.NetId : 0));
        w.Write(bomb.Position);
        w.Write(bomb.TimeLeft);
        w.Write((ushort)(bomb.User != null ? bomb.User.NetId : 0));
        w.Write(bomb.UseProgress);
        w.Write(bomb.Site ?? "");
    }

    void WriteCombatants(BinaryWriter w, SkinTable skins)
    {
        w.Write((byte)gm.Combatants.Count);
        foreach (var c in gm.Combatants) WriteCombatant(w, c, skins);
    }

    void WriteCombatant(BinaryWriter w, Combatant c, SkinTable skins)
    {
        var current = c.Current;
        w.Write((ushort)c.NetId);
        w.Write(c.DisplayName ?? "");
        w.Write((byte)c.Team);
        w.Write((byte)((c.IsHuman ? 1 : 0) | (c.Helmet ? 2 : 0) | (c.HasDefuseKit ? 4 : 0) | (c.Scoped ? 8 : 0)
                       | (current != null && current.AutoMode ? 16 : 0) | NetCharacterSkin.ToFlags(c.CharacterSkin)));
        w.Write(c.transform.position);
        w.Write(c.transform.eulerAngles.y);
        w.Write((byte)Mathf.RoundToInt(c.Height * 100f));
        w.Write((byte)Mathf.Clamp(c.Health, 0, 255));
        w.Write((byte)Mathf.Clamp(c.Armor, 0, 255));
        w.Write((ushort)Mathf.Clamp(c.Money, 0, 65535));
        w.Write((byte)Mathf.Clamp(c.Kills, 0, 255));
        w.Write((byte)Mathf.Clamp(c.Deaths, 0, 255));
        w.Write((byte)WeaponData.IndexOf(c.Primary?.Data));
        w.Write((byte)WeaponData.IndexOf(c.Secondary?.Data));
        w.Write((ushort)Mathf.Clamp(c.Primary?.SellPrice ?? 0, 0, 65535));
        w.Write((ushort)Mathf.Clamp(c.Secondary?.SellPrice ?? 0, 0, 65535));
        w.Write((byte)(current != null ? current.Data.Slot : WeaponSlot.Knife));
        w.Write((byte)Mathf.Clamp(current?.Mag ?? 0, 0, 255));
        w.Write((ushort)Mathf.Clamp(current?.Reserve ?? 0, 0, 65535));
        w.Write((byte)Mathf.RoundToInt(c.ReloadProgress * 255f));
        w.Write((byte)(c.SpawnCount & 0xFF));
        w.Write((byte)skins.Add(WeaponSkins.IdOf(c, c.Primary)));
        w.Write((byte)skins.Add(WeaponSkins.IdOf(c, c.Secondary)));
        w.Write((byte)skins.Add(WeaponSkins.IdOf(c, c.Knife)));
    }

    void WriteKillFeed(BinaryWriter w)
    {
        w.Write((byte)gm.KillFeed.Count);
        foreach (var kill in gm.KillFeed)
        {
            w.Write(kill.Killer ?? "");
            w.Write(kill.Victim ?? "");
            w.Write(kill.Weapon ?? "");
            w.Write((byte)kill.KillerTeam);
            w.Write((byte)kill.VictimTeam);
            w.Write((byte)((kill.Headshot ? 1 : 0) | (kill.Noscope ? 2 : 0) | (kill.Wallbang ? 4 : 0)));   // 4: since 1.22.11
            w.Write(Time.time - kill.Time);
        }
    }

    // Events: things that happen once (a shot, an impact), sent right away instead of in the snapshot.

    public void RecordFire(Combatant shooter, WeaponData weapon, Vector3 muzzle)
    {
        if (!Recording) return;
        var w = BeginEvent(Ev.Fire);
        w.Write((ushort)shooter.NetId);
        w.Write((byte)WeaponData.IndexOf(weapon));
        w.Write(muzzle);
    }

    public void RecordTracer(Vector3 from, Vector3 to)
    {
        if (!Recording) return;
        var w = BeginEvent(Ev.Tracer);
        w.Write(from);
        w.Write(to);
    }

    public void RecordImpact(Vector3 point, Vector3 normal)
    {
        if (!Recording) return;
        var w = BeginEvent(Ev.Impact);
        w.Write(point);
        w.Write(normal);
    }

    public void RecordBlood(Vector3 point)
    {
        if (!Recording) return;
        BeginEvent(Ev.Blood).Write(point);
    }

    public void RecordRocket(Combatant shooter, Vector3 position, Vector3 direction, WeaponData weapon)
    {
        if (!Recording) return;
        var w = BeginEvent(Ev.Rocket);
        w.Write((ushort)(shooter != null ? shooter.NetId : 0));
        w.Write(position);
        w.Write(direction);
        w.Write((byte)WeaponData.IndexOf(weapon));
    }

    public void RecordHitMarker(Combatant shooter, bool headshot, bool kill)
    {
        if (!Recording) return;
        var w = BeginEvent(Ev.HitMarker);
        w.Write((ushort)shooter.NetId);
        w.Write(headshot);
        w.Write(kill);
    }

    BinaryWriter BeginEvent(Ev type)
    {
        if (eventCount >= 200 || events.Length > 1100) FlushEvents();
        eventWriter.Write((byte)type);
        eventCount++;
        return eventWriter;
    }

    void FlushEvents()
    {
        if (eventCount == 0) return;
        eventWriter.Flush();
        byte[] payload = events.ToArray();
        var packet = new byte[payload.Length + 2];
        packet[0] = (byte)Msg.Events;
        packet[1] = (byte)eventCount;
        Buffer.BlockCopy(payload, 0, packet, 2, payload.Length);
        foreach (var peer in Peers)
            if (!peer.Away) Send(packet, peer.EndPoint);
        events.SetLength(0);
        eventCount = 0;
    }

    // ----------------------------------------------------------------- client

    void ClientReceive(BinaryReader reader, IPEndPoint from)
    {
        if (!from.Address.Equals(hostEndPoint.Address) || from.Port != hostEndPoint.Port) return;
        lastHeardFromHost = Time.unscaledTime;
        switch ((Msg)reader.ReadByte())
        {
            case Msg.Welcome:
                HostName = reader.ReadString();
                PingMs = (Time.unscaledTime - reader.ReadSingle()) * 1000f;
                ReadHostDifficulty(reader);
                if (!Connected) Debug.Log($"[Net] Connected to {HostName} (ping {PingMs:0} ms)");
                Connected = true;
                Status = "";
                break;
            case Msg.Lobby:
                // Online: the game server went back to the room's lobby after the match; this player stays.
                if (gm.IsClient)
                {
                    gm.EndClientMatch();
                    ForgetStickerTable();
                    ForgetExtras();
                    ForgetCrowd();
                }
                HostName = reader.ReadString();
                LobbySettings = reader.ReadString();
                if (gm.State != MatchState.Menu) reader.ReadString();
                else if (!gm.UseHostMap(reader.ReadString())) return;   // the host's map shows behind the lobby (or: left)
                LobbyPlayers.Clear();
                int count = reader.ReadByte();
                for (int i = 0; i < count; i++) LobbyPlayers.Add(reader.ReadString());
                ReadHostDifficulty(reader);
                Connected = true;
                break;
            case Msg.Snapshot:
                Connected = true;
                ReadSnapshot(reader);
                break;
            case Msg.Events:
                PlayEvents(reader);
                break;
            case Msg.Ended:
                gm.OnNetworkGameEnded(Connected ? "The host ended the game."
                                                : "The host has another version of Low Strike. Use the same version on both.");
                break;
            case Msg.Reject:
                gm.OnNetworkGameEnded(reader.ReadString());
                break;
            case Msg.SkinWant:
                ClientSkinWant(reader);
                break;
            case Msg.SkinChunk:
                ReceiveSkinChunk(reader, null);
                break;
            case Msg.Stickers:
                if (!NoStickerNet) ReadStickers(reader);
                break;
            case Msg.Extras:
                if (!NoExtrasNet) ReadExtras(reader);
                break;
            case Msg.Part:
                TakePart(reader, from);
                break;
            case Msg.Crowd:
                ReadCrowd(reader);
                break;
            case Msg.VoiceRelay:
                {
                    string speaker = reader.ReadString();
                    reader.ReadUInt16();   // sequence number
                    int offset = (int)reader.BaseStream.Position;
                    byte[] frame = ((MemoryStream)reader.BaseStream).ToArray();
                    VoiceChat.Instance?.Receive(speaker, frame, offset, frame.Length - offset);
                }
                break;
        }
    }

    void ReadSnapshot(BinaryReader r)
    {
        int myId = r.ReadUInt16();
        string resupply = r.ReadString();

        var match = new NetMatchState
        {
            State = (MatchState)r.ReadByte(),
            Round = r.ReadByte(),
            TerroristWins = r.ReadByte(),
            SwatWins = r.ReadByte(),
            RoundsToWin = r.ReadByte(),
            Remaining = r.ReadSingle(),
            BuyTimeLeft = r.ReadSingle(),
            Banner = r.ReadString(),
        };
        sbyte winner = r.ReadSByte();
        match.LastWinner = winner >= 0 ? (Team)winner : (Team?)null;
        match.FriendlyFire = r.ReadBoolean();
        match.Message = r.ReadString();
        match.MessageLeft = r.ReadSingle();
        match.MapId = r.ReadString();
        string closed = r.ReadString();
        match.ClosedSite = closed == "A" || closed == "B" ? closed : null;
        match.Warmup = r.ReadBoolean();
        match.CheatsForEveryone = r.ReadBoolean();

        var bombState = (BombState)r.ReadByte();
        int carrierId = r.ReadUInt16();
        Vector3 bombPosition = r.ReadVector3();
        float bombTimeLeft = r.ReadSingle();
        int userId = r.ReadUInt16();
        float useProgress = r.ReadSingle();
        string site = r.ReadString();
        var skins = SkinTable.Read(r);
        gm.Drops.Read(r, skins);

        int count = r.ReadByte();
        bool crowd = count == InPacketsOfTheirOwn;   // only their numbers are here (NetSession.Crowd)
        if (crowd)
        {
            ReadNumbers(r);
            count = 0;
        }
        else crowdIn.Clear();
        var states = new List<NetCombatantState>(count);
        for (int i = 0; i < count; i++) states.Add(ReadCombatant(r, skins));

        int feedCount = r.ReadByte();
        var feed = new List<KillFeedEntry>(feedCount);
        for (int i = 0; i < feedCount; i++)
        {
            var kill = new KillFeedEntry
            {
                Killer = r.ReadString(),
                Victim = r.ReadString(),
                Weapon = r.ReadString(),
                KillerTeam = (Team)r.ReadByte(),
                VictimTeam = (Team)r.ReadByte(),
            };
            int flags = r.ReadByte();
            kill.Headshot = (flags & 1) != 0;
            kill.Noscope = (flags & 2) != 0;
            kill.Wallbang = (flags & 4) != 0;
            kill.Time = Time.time - r.ReadSingle();
            feed.Add(kill);
        }
        int mode = ReadMode(r);

        MyNetId = myId;
        if (OlderStreet(match.MapId, mode))
        {
            gm.OnNetworkGameEnded("The host has another version of Low Strike. Use the same version on both.");
            return;
        }
        if (gm.Map.Id != match.MapId && !gm.UseHostMap(match.MapId)) return;   // a map this game cannot play: it has left
        if (!gm.IsClient)
        {
            // The host's difficulty may have changed just before it started: its Welcome (the answer) says the final one.
            if (!OnlineClient) SendHello();
            ForgetStickerTable();   // NetIds start again
            ForgetExtras();
            crowdNumberIn = -1;
            gm.BeginClientMatch();
        }
        ApplyMode(mode);
        gm.ApplyNetMatch(match, resupply);
        var ids = new HashSet<int>();
        foreach (var state in states)
        {
            ids.Add(state.NetId);
            gm.ApplyNetCombatant(state, myId);
        }
        gm.RemoveNetCombatantsExcept(crowd ? crowdIn : ids);
        gm.ApplyNetKillFeed(feed);
        gm.Bomb.ApplyNet(bombState, gm.FindByNetId(carrierId), bombPosition, bombTimeLeft, gm.FindByNetId(userId), useProgress, site);
    }

    static NetCombatantState ReadCombatant(BinaryReader r, SkinTable skins)
    {
        var s = new NetCombatantState
        {
            NetId = r.ReadUInt16(),
            Name = r.ReadString(),
            Team = (Team)r.ReadByte(),
        };
        int flags = r.ReadByte();
        s.IsHuman = (flags & 1) != 0;
        s.Helmet = (flags & 2) != 0;
        s.HasKit = (flags & 4) != 0;
        s.Scoped = (flags & 8) != 0;
        s.AutoMode = (flags & 16) != 0;
        s.CharacterSkin = NetCharacterSkin.FromFlags(flags);
        s.Position = r.ReadVector3();
        s.Yaw = r.ReadSingle();
        s.Height = r.ReadByte() / 100f;
        s.Health = r.ReadByte();
        s.Armor = r.ReadByte();
        s.Money = r.ReadUInt16();
        s.Kills = r.ReadByte();
        s.Deaths = r.ReadByte();
        s.Primary = WeaponData.FromIndex(r.ReadByte());
        s.Secondary = WeaponData.FromIndex(r.ReadByte());
        s.PrimarySell = r.ReadUInt16();
        s.SecondarySell = r.ReadUInt16();
        s.Slot = (WeaponSlot)r.ReadByte();
        s.Mag = r.ReadByte();
        s.Reserve = r.ReadUInt16();
        s.Reload = r.ReadByte() / 255f;
        s.SpawnCount = r.ReadByte();
        s.PrimarySkin = skins[r.ReadByte()];
        s.SecondarySkin = skins[r.ReadByte()];
        s.KnifeSkin = skins[r.ReadByte()];
        return s;
    }

    void PlayEvents(BinaryReader r)
    {
        int count = r.ReadByte();
        for (int i = 0; i < count; i++)
        {
            switch ((Ev)r.ReadByte())
            {
                case Ev.Fire:
                {
                    int id = r.ReadUInt16();
                    var weapon = WeaponData.FromIndex(r.ReadByte());
                    Vector3 muzzle = r.ReadVector3();
                    if (id == MyNetId || weapon == null) break;   // our own shots already played
                    SoundFX.PlayShot(weapon, muzzle, false);
                    if (!weapon.IsMelee) Effects.MuzzleFlash(muzzle, weapon.Muffled);
                    break;
                }
                case Ev.Tracer:
                {
                    Vector3 from = r.ReadVector3();
                    Vector3 to = r.ReadVector3();
                    Effects.Tracer(from, to);
                    break;
                }
                case Ev.Impact:
                {
                    Vector3 point = r.ReadVector3();
                    Vector3 normal = r.ReadVector3();
                    Effects.BulletHole(point, normal);
                    break;
                }
                case Ev.Blood:
                    Effects.Blood(r.ReadVector3());
                    break;
                case Ev.Rocket:
                {
                    var shooter = gm.FindByNetId(r.ReadUInt16());
                    Vector3 position = r.ReadVector3();
                    Vector3 direction = r.ReadVector3();
                    var weapon = WeaponData.FromIndex(r.ReadByte());
                    if (weapon != null) Rocket.Launch(shooter, position, direction, weapon, visualOnly: true);
                    break;
                }
                case Ev.HitMarker:
                {
                    int id = r.ReadUInt16();
                    bool headshot = r.ReadBoolean();
                    bool kill = r.ReadBoolean();
                    if (id == MyNetId) gm.ShowHitMarker(headshot, kill);
                    break;
                }
                default:
                    return;   // unknown event: the rest of the packet cannot be read
            }
        }
    }

    void ClientSend()
    {
        float now = Time.unscaledTime;
        if (!Connected)
        {
            if (now >= nextHello)
            {
                nextHello = now + 0.5f;
                SendHello();
            }
            if (now - connectStarted > (OnlineClient ? 10f : 6f))
            {
                bool online = OnlineClient;
                string target = hostLabel;
                Stop();
                LastEndWasDrop = online;
                Status = online ? "The game server does not answer. It may be restarting: try again in a minute."
                                : $"No answer from {target}. Is a game hosted there, and did that PC allow Low Strike through its firewall?";
            }
            return;
        }
        if (now - lastHeardFromHost > Timeout)
        {
            gm.OnNetworkGameEnded(OnlineClient ? "Lost the connection to the game server." : "Lost the connection to the host.");
            LastEndWasDrop = true;
            return;
        }

        var player = gm.IsClient ? gm.Player : null;
        // LAN: an admin's pass that came after joining (logged in just before) goes to the host in one more Hello.
        string pass = OnlineClient || gm.Online == null ? null : gm.Online.LanPass;
        if (pass != null && pass != lanPassSent)
        {
            lanPassSent = pass;
            SendHello();
        }
        if (player != null)
        {
            if (now >= nextInput)
            {
                nextInput = now + InputInterval;
                SendInput(player);
            }
            // An admin's FPS counter shows the ping to this game (GameUI.DrawFps). In a match only Inputs go to the host,
            // so a Hello a second keeps measuring it: the host answers a player it knows with a Welcome and nothing else.
            if (now >= nextHello && GameSettings.ShowFps && Cheats.IsAdmin(gm))
            {
                nextHello = now + 1f;
                SendHello();
            }
        }
        else if (now >= nextHello)
        {
            nextHello = now + 1f;
            SendHello();   // keeps the connection alive in the lobby
        }
        UpdateSkinSharing();
    }

    void SendHello()
    {
        Send(Packet(w =>
        {
            w.Write((byte)Msg.Hello);
            w.Write(ProtocolVersion);
            w.Write(PlayerName);
            w.Write((byte)(PreferSpectator && OnlineClient ? 2 : (int)PreferredTeam));
            w.Write(WeaponSkins.EncodeChoices(WeaponSkins.EquippedChoices()));
            // Online, the room's ticket; in a LAN game, an admin's pass (or nothing), which the host checks online.
            string lanPass = gm.Online != null ? gm.Online.LanPass : null;
            if (string.IsNullOrEmpty(ticket)) lanPassSent = lanPass;
            w.Write(!string.IsNullOrEmpty(ticket) ? ticket : lanPass ?? "");
            w.Write(Time.unscaledTime);
            if (!NoStickerNet)
            {
                w.Write(WeaponStickers.Encode(WeaponStickers.ChosenAll()));
                w.Write(NetCharacterSkin.EquippedChoices());
                if (!NoExtrasNet) w.Write(ExtrasLevel);
            }
        }), hostEndPoint);
    }

    void SendInput(PlayerController player)
    {
        var self = player.Self;
        Send(Packet(w =>
        {
            w.Write((byte)Msg.Input);
            w.Write((byte)(self.SpawnCount & 0xFF));
            w.Write(player.transform.position);
            w.Write(player.transform.eulerAngles.y);
            w.Write(self.Height);
            w.Write((byte)((player.UseHeld ? 1 : 0) | (player.IsScoped ? 2 : 0)));
        }), hostEndPoint);
    }

    public void SendFire(Vector3 direction, float spread)
    {
        if (!IsClient) return;
        Send(Packet(w =>
        {
            w.Write((byte)Msg.Fire);
            w.Write(direction);
            w.Write(spread);
        }), hostEndPoint);
    }

    public void SendAction(NetAction action, int argument)
    {
        if (!IsClient) return;
        Send(Packet(w =>
        {
            w.Write((byte)Msg.Action);
            w.Write((byte)action);
            w.Write(argument);
        }), hostEndPoint);
    }

    /// <summary>One 20 ms voice frame from this player: a client sends it to the host, the host to every client.</summary>
    public void SendVoice(ushort sequence, byte[] frame)
    {
        if (IsClient && Connected)
        {
            Send(Packet(w =>
            {
                w.Write((byte)Msg.Voice);
                w.Write(sequence);
                w.Write(frame);
            }), hostEndPoint);
        }
        else if (IsHost && Peers.Count > 0)
        {
            byte[] packet = VoicePacket(HostName, sequence, frame, 0, frame.Length);
            foreach (var peer in Peers)
                if (!peer.Away) Send(packet, peer.EndPoint);
        }
    }

    static byte[] VoicePacket(string speaker, ushort sequence, byte[] frame, int offset, int count) => Packet(w =>
    {
        w.Write((byte)Msg.VoiceRelay);
        w.Write(speaker);
        w.Write(sequence);
        w.Write(frame, offset, count);
    });

    // ----------------------------------------------------------------- helpers

    void Send(byte[] data, IPEndPoint to)
    {
        if (web != null)
        {
            if (to != null && to.Equals(hostEndPoint)) web.Send(data);   // the browser only ever talks to its game host
            return;
        }
        if (socket == null || to == null) return;
        try
        {
            socket.Send(data, data.Length, to);
        }
        catch (SocketException)
        {
            // Unreachable for a moment (e.g. a broadcast address without a route): the next send retries.
        }
    }

    // A 1.22.5 host ends its welcome and lobby with its bots' difficulty (an older host's end before it).
    void ReadHostDifficulty(BinaryReader reader)
    {
        if (reader.BaseStream.Position >= reader.BaseStream.Length) return;
        int level = reader.ReadByte() - 1;
        if (level >= (int)BotDifficulty.Easy && level <= (int)BotDifficulty.Extreme) HostDifficulty = (BotDifficulty)level;
    }

    static byte[] Packet(Action<BinaryWriter> write)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            write(writer);
            writer.Flush();
            return stream.ToArray();
        }
    }

    public static string TeamName(Team team) => team == Team.Terrorists ? "Terrorists" : "SWAT";

    static string CleanName(string name)
    {
        name = (name ?? "").Replace("|", "").Trim();
        if (name.Length > 16) name = name.Substring(0, 16);
        return name.Length > 0 ? name : "Player";
    }

    string UniqueName(string name)
    {
        string unique = name;
        for (int n = 2; (unique == HostName && !OnlineHost) || Peers.Exists(p => p.Name == unique) || gm.Combatants.Exists(c => c.DisplayName == unique); n++)
            unique = $"{name} {n}";
        return unique;
    }
}
