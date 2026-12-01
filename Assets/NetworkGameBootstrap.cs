using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// Starts the NGO session and points its UDP transport at port 7777.
/// Dedicated-server builds start automatically via UNITY_SERVER.
/// </summary>
public class NetworkGameBootstrap : MonoBehaviour
{
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private string address = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    private string addressInput;
    private NetworkManager manager;
    private UnityTransport transport;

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

        GameObject scenePlayer = GameObject.Find("CapsulePlayer");
        if (scenePlayer != null) scenePlayer.SetActive(false);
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
        Configure();
        if (manager != null) manager.StartHost();
    }

    public void StartClient()
    {
        Configure();
        if (manager == null || transport == null) return;
        transport.SetConnectionData(addressInput, port);
        manager.StartClient();
    }

    public void StartServer()
    {
        Configure();
        if (manager != null) manager.StartServer();
    }

    private void OnGUI()
    {
#if UNITY_SERVER
        return;
#else
        if (manager != null && manager.IsListening) return;

        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 28 };
        GUIStyle field = new GUIStyle(GUI.skin.textField) { fontSize = 28, fixedHeight = 50f };
        GUIStyle button = new GUIStyle(GUI.skin.button) { fontSize = 28, fixedHeight = 60f };

        GUILayout.BeginArea(new Rect(20f, 20f, 640f, 320f), GUI.skin.box);
        GUILayout.Label("Multiplayer", label);
        GUILayout.Space(12f);
        addressInput = GUILayout.TextField(addressInput, field);
        GUILayout.Space(12f);
        if (GUILayout.Button("Host", button)) StartHost();
        GUILayout.Space(8f);
        if (GUILayout.Button("Client", button)) StartClient();
        GUILayout.EndArea();
#endif
    }
}
