using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// Starts the NGO session on UDP 7777, asks for a player name, and shows join notices.
/// Dedicated-server builds start automatically via UNITY_SERVER.
/// </summary>
public class NetworkGameBootstrap : MonoBehaviour
{
    public static string PlayerName { get; private set; } = "Player";
    private static readonly List<string> JoinMessages = new List<string>();

    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private string address = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    private string nameInput = "Player";
    private string addressInput;
    private string portInput = "7777";
    private NetworkManager manager;
    private UnityTransport transport;

    public static void AddJoinMessage(string name)
    {
        string message = name + " joined";
        if (!JoinMessages.Contains(message)) JoinMessages.Add(message);
    }

    private void Awake()
    {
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
        Configure();
#if UNITY_SERVER
        StartServer();
#endif
    }

    private void Configure()
    {
        if (manager == null) manager = NetworkManager.Singleton;
        if (manager == null) return;
        if (transport == null) transport = GetComponent<UnityTransport>();

        if (manager.NetworkConfig == null)
            manager.NetworkConfig = new NetworkConfig();

        if (transport != null)
        {
            manager.NetworkConfig.NetworkTransport = transport;
            transport.SetConnectionData(address, port);
        }

        if (playerPrefab != null)
            manager.NetworkConfig.PlayerPrefab = playerPrefab;
    }

    public void StartHost()
    {
        if (!CommitName()) return;
        Configure();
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
        manager.StartClient();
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

    public void StartServer()
    {
        Configure();
        if (manager != null) manager.StartServer();
    }

    private bool CommitName()
    {
        string name = string.IsNullOrWhiteSpace(nameInput) ? "Player" : nameInput.Trim();
        if (name.Length > 24) name = name.Substring(0, 24);
        PlayerName = name;
        return true;
    }

    private void OnGUI()
    {
#if !UNITY_SERVER
        if (manager != null && manager.IsListening)
        {
            DrawJoinMessages();
            return;
        }

        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 28 };
        GUIStyle field = new GUIStyle(GUI.skin.textField) { fontSize = 28, fixedHeight = 50f };
        GUIStyle button = new GUIStyle(GUI.skin.button) { fontSize = 28, fixedHeight = 60f };

        GUILayout.BeginArea(new Rect(20f, 20f, 640f, 480f), GUI.skin.box);
        GUILayout.Label("Name", label);
        nameInput = GUILayout.TextField(nameInput, field);
        GUILayout.Space(8f);
        GUILayout.Label("Server address", label);
        addressInput = GUILayout.TextField(addressInput, field);
        GUILayout.Space(8f);
        GUILayout.Label("Port", label);
        portInput = GUILayout.TextField(portInput, field);
        GUILayout.Space(12f);
        if (GUILayout.Button("Host", button)) StartHost();
        GUILayout.Space(8f);
        if (GUILayout.Button("Client", button)) StartClient();
        GUILayout.EndArea();

        DrawJoinMessages();
#endif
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
