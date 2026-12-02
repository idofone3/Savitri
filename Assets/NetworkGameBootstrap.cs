using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// Menu, lobby and game-start gate for the NGO session on UDP port 7777.
/// </summary>
public class NetworkGameBootstrap : NetworkBehaviour
{
    public static string PlayerName { get; private set; } = "Player";
    public static string ConnectionStatus { get; private set; } = "Not connected";

    public static bool GameStarted =>
        Instance != null && Instance.gameStarted != null && Instance.gameStarted.Value;

    public static NetworkList<FixedString64Bytes> LobbyNames => Instance?.lobbyNames;

    private static NetworkGameBootstrap Instance;
    private static readonly List<string> JoinMessages = new List<string>();

    private readonly NetworkVariable<bool> gameStarted = new NetworkVariable<bool>(false);
    private readonly NetworkList<FixedString64Bytes> lobbyNames = new NetworkList<FixedString64Bytes>();

    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private string address = "147.185.221.221";
    [SerializeField] private ushort port = 7777;

    private string nameInput = "Player";
    private string addressInput;
    private string portInput = "32091";
    private NetworkManager manager;
    private UnityTransport transport;

    public static void AddJoinMessage(string name)
    {
        string message = name + " joined";
        if (!JoinMessages.Contains(message)) JoinMessages.Add(message);
    }

    public static void AddLobbyName(string name)
    {
        if (Instance == null || !Instance.IsServer) return;
        FixedString64Bytes entry = new FixedString64Bytes(name);
        if (!Instance.lobbyNames.Contains(entry)) Instance.lobbyNames.Add(entry);
    }

    public override void OnNetworkSpawn()
    {
        Instance = this;
    }

    private void Awake()
    {
        Instance = this;

        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "-port", StringComparison.OrdinalIgnoreCase) &&
                ushort.TryParse(args[i + 1], out ushort parsed))
            {
                port = parsed;
            }
        }

        manager = NetworkManager.Singleton;
        transport = GetComponent<UnityTransport>();
        addressInput = address;
    }

    private void Start()
    {
        if (manager == null) manager = NetworkManager.Singleton;
        if (manager != null)
        {
            manager.OnClientConnectedCallback += OnClientConnected;
            manager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        Configure();
#if UNITY_SERVER
        StartServer();
#endif
    }

    public override void OnDestroy()
    {
        if (manager != null)
        {
            manager.OnClientConnectedCallback -= OnClientConnected;
            manager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
        if (Instance == this) Instance = null;
    }

    private void Configure()
    {
        if (manager == null) manager = NetworkManager.Singleton;
        if (manager == null) return;
        if (transport == null) transport = GetComponent<UnityTransport>();

        if (manager.NetworkConfig == null)
            manager.NetworkConfig = new NetworkConfig();

        if (transport != null)
            manager.NetworkConfig.NetworkTransport = transport;

        if (playerPrefab != null)
            manager.NetworkConfig.PlayerPrefab = playerPrefab;
    }

    private static void OnClientConnected(ulong clientId)
    {
        ConnectionStatus = "Connected as " + PlayerName;
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (manager == null) return;
        if (manager.IsClient && clientId == manager.LocalClientId)
        {
            ConnectionStatus = "Disconnected - check address and port";
            manager.Shutdown();
        }
    }

    public void StartHost()
    {
        if (!CommitName()) return;
        Configure();
        transport?.SetConnectionData("0.0.0.0", port);
        ConnectionStatus = "Starting lobby on port " + port + "...";
        if (manager != null) manager.StartHost();
    }

    public void StartClient()
    {
        if (!CommitName()) return;
        Configure();
        if (manager == null || transport == null) return;

        string host = addressInput;
        ushort clientPort = ushort.TryParse(portInput, out ushort parsedPort) ? parsedPort : port;
        ParseEndpoint(ref host, ref clientPort);

        transport.SetConnectionData(host, clientPort);
        ConnectionStatus = "Joining " + host + ":" + clientPort + "...";
        manager.StartClient();
    }

    public void JoinLocal()
    {
        addressInput = "127.0.0.1";
        portInput = "7777";
        StartClient();
    }

    public void StartServer()
    {
        Configure();
        transport?.SetConnectionData("0.0.0.0", port);
        if (manager != null) manager.StartServer();
    }

    public void StartMatch()
    {
        if (manager == null || !manager.IsHost) return;
        gameStarted.Value = true;
        ConnectionStatus = "Game started";
    }

    private bool CommitName()
    {
        string name = string.IsNullOrWhiteSpace(nameInput) ? "Player" : nameInput.Trim();
        if (name.Length > 24) name = name.Substring(0, 24);
        PlayerName = name;
        return true;
    }

    private static void ParseEndpoint(ref string host, ref ushort clientPort)
    {
        host = host.Trim();
        int colon = host.LastIndexOf(':');
        if (colon <= 0 || colon == host.Length - 1) return;

        string portText = host.Substring(colon + 1);
        if (ushort.TryParse(portText, out ushort parsed))
        {
            clientPort = parsed;
            host = host.Substring(0, colon);
        }
    }

    private string LatencyText()
    {
        if (manager != null && manager.IsHost) return "host (local)";
        if (transport == null || manager == null || !manager.IsClient) return "waiting";
        return transport.GetCurrentRtt(NetworkManager.ServerClientId) + " ms";
    }

    private void OnGUI()
    {
#if !UNITY_SERVER
        if (manager == null || !manager.IsListening) DrawMenu();
        else if (!GameStarted) DrawLobby();
        else DrawInGameStatus();

        DrawJoinMessages();
#endif
    }

    private void DrawMenu()
    {
        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 28 };
        GUIStyle field = new GUIStyle(GUI.skin.textField) { fontSize = 28, fixedHeight = 50f };
        GUIStyle button = new GUIStyle(GUI.skin.button) { fontSize = 28, fixedHeight = 60f };

        GUILayout.BeginArea(new Rect(20f, 20f, 640f, 560f), GUI.skin.box);
        GUILayout.Label("Name", label);
        nameInput = GUILayout.TextField(nameInput, field);
        GUILayout.Space(8f);
        GUILayout.Label("Tunnel address", label);
        addressInput = GUILayout.TextField(addressInput, field);
        GUILayout.Space(8f);
        GUILayout.Label("Port", label);
        portInput = GUILayout.TextField(portInput, field);
        GUILayout.Space(12f);
        if (GUILayout.Button("Start Game (host)", button)) StartHost();
        GUILayout.Space(8f);
        if (GUILayout.Button("Join", button)) StartClient();
        GUILayout.Space(8f);
        if (GUILayout.Button("Join Local (127.0.0.1:7777)", button)) JoinLocal();
        GUILayout.EndArea();
    }

    private void DrawLobby()
    {
        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 28 };
        GUIStyle button = new GUIStyle(GUI.skin.button) { fontSize = 28, fixedHeight = 60f };

        GUILayout.BeginArea(new Rect(20f, 20f, 640f, 560f), GUI.skin.box);
        GUILayout.Label("Lobby", label);
        GUILayout.Label("Tunnel: " + addressInput + ":" + portInput, label);
        GUILayout.Label("Status: " + ConnectionStatus, label);
        GUILayout.Label("Latency: " + LatencyText(), label);
        GUILayout.Space(12f);

        GUILayout.Label("Players:", label);
        if (LobbyNames != null)
        {
            foreach (FixedString64Bytes entry in LobbyNames)
                GUILayout.Label("  - " + entry.ToString(), label);
        }
        GUILayout.Space(12f);

        if (manager != null && manager.IsHost)
        {
            if (GUILayout.Button("Start Game", button)) StartMatch();
        }
        else
        {
            GUILayout.Label("Waiting for host to start the game...", label);
        }
        GUILayout.EndArea();
    }

    private void DrawInGameStatus()
    {
        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 22 };
        GUILayout.BeginArea(new Rect(20f, 20f, 520f, 100f), GUI.skin.box);
        GUILayout.Label(ConnectionStatus + " | " + LatencyText(), label);
        GUILayout.EndArea();
    }

    private static void DrawJoinMessages()
    {
        if (JoinMessages.Count == 0) return;

        GUIStyle style = new GUIStyle(GUI.skin.label) { fontSize = 28 };
        Rect rect = new Rect(Screen.width - 460f, 20f, 440f, JoinMessages.Count * 40f + 20f);
        GUILayout.BeginArea(rect);
        foreach (string message in JoinMessages) GUILayout.Label(message, style);
        GUILayout.EndArea();
    }
}
