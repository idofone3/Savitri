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

        if (NetworkManager.Singleton == null) return;

        ConfigureTransport();

        if (playerPrefab != null && NetworkManager.Singleton.NetworkConfig != null)
            NetworkManager.Singleton.NetworkConfig.PlayerPrefab = playerPrefab;

        GameObject scenePlayer = GameObject.Find("CapsulePlayer");
        if (scenePlayer != null) scenePlayer.SetActive(false);

        addressInput = address;
    }

    private void Start()
    {
#if UNITY_SERVER
        StartServer();
#endif
    }

    private void ConfigureTransport()
    {
        UnityTransport transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
        if (transport == null) return;
        transport.SetConnectionData(address, port);
    }

    public void StartHost()
    {
        ConfigureTransport();
        NetworkManager.Singleton.StartHost();
    }

    public void StartClient()
    {
        NetworkManager.Singleton.GetComponent<UnityTransport>()?.SetConnectionData(addressInput, port);
        NetworkManager.Singleton.StartClient();
    }

    public void StartServer()
    {
        ConfigureTransport();
        NetworkManager.Singleton.StartServer();
    }

    private void OnGUI()
    {
#if UNITY_SERVER
        return;
#else
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) return;

        GUILayout.BeginArea(new Rect(20f, 20f, 320f, 180f), GUI.skin.box);
        GUILayout.Label("Multiplayer");
        addressInput = GUILayout.TextField(addressInput);

        if (GUILayout.Button("Host")) StartHost();
        if (GUILayout.Button("Client")) StartClient();
        GUILayout.EndArea();
#endif
    }
}
