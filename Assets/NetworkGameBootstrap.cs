using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// Connects to the dedicated server, then runs a room browser + lobby.
/// Rooms and their members are server-authoritative and replicated to all clients.
/// </summary>
public class NetworkGameBootstrap : NetworkBehaviour
{
    public struct RoomInfo : INetworkSerializable, IEquatable<RoomInfo>
    {
        public int Id;
        public int HostClientId;
        public FixedString64Bytes HostName;
        public int PlayerCount;
        public bool Started;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Id);
            serializer.SerializeValue(ref HostClientId);
            serializer.SerializeValue(ref HostName);
            serializer.SerializeValue(ref PlayerCount);
            serializer.SerializeValue(ref Started);
        }

        public bool Equals(RoomInfo other) =>
            Id == other.Id && HostClientId == other.HostClientId &&
            HostName.Equals(other.HostName) && PlayerCount == other.PlayerCount &&
            Started == other.Started;
    }

    public static string PlayerName { get; private set; } = "Player";
    public static string ConnectionStatus { get; private set; } = "Not connected";
    public static NetworkList<RoomInfo> Rooms => Instance?.rooms;
    public static NetworkList<FixedString128Bytes> RoomMembers => Instance?.roomMembers;

    private static NetworkGameBootstrap Instance;
    private static readonly List<string> JoinMessages = new List<string>();
    private static NetworkManager Manager;
    private static UnityTransport Transport;

    private readonly NetworkList<RoomInfo> rooms = new NetworkList<RoomInfo>();
    private readonly NetworkList<FixedString128Bytes> roomMembers = new NetworkList<FixedString128Bytes>();

    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private string address = "147.185.221.221";
    [SerializeField] private ushort port = 32091;

    private string nameInput = "Player";
    private string addressInput;
    private string portInput = "32091";
    private int nextRoomId = 1;

    public static void AddJoinMessage(string name)
    {
        string message = name + " joined";
        if (!JoinMessages.Contains(message)) JoinMessages.Add(message);
    }

    public static int LocalRoomId()
    {
        if (Manager == null || !Manager.IsClient || Manager.LocalClient.PlayerObject == null) return -1;
        return Manager.LocalClient.PlayerObject.GetComponent<JoystickCapsuleController>().RoomId.Value;
    }

    public static bool IsRoomStarted(int roomId)
    {
        if (Instance == null) return false;
        foreach (RoomInfo room in Instance.rooms)
            if (room.Id == roomId) return room.Started;
        return false;
    }

    public static bool IsLocalRoomHost()
    {
        int localRoom = LocalRoomId();
        if (Instance == null || localRoom < 0) return false;
        foreach (RoomInfo room in Instance.rooms)
            if (room.Id == localRoom) return room.HostClientId == (int)Manager.LocalClientId;
        return false;
    }

    public static bool SameRoom(int other) => LocalRoomId() == other;

    public override void OnNetworkSpawn()
    {
        Instance = this;
    }

    private void Awake()
    {
        Instance = this;
        Manager = NetworkManager.Singleton;
        Transport = GetComponent<UnityTransport>();
        addressInput = address;
        portInput = port.ToString();
    }

    private void Start()
    {
        if (Manager == null) Manager = NetworkManager.Singleton;
        if (Manager != null)
        {
            Manager.OnClientConnectedCallback += OnClientConnected;
            Manager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        if (Manager != null && Manager.NetworkConfig != null)
        {
            if (Transport != null) Manager.NetworkConfig.NetworkTransport = Transport;
            if (playerPrefab != null) Manager.NetworkConfig.PlayerPrefab = playerPrefab;
        }
    }

    public override void OnDestroy()
    {
        if (Manager != null)
        {
            Manager.OnClientConnectedCallback -= OnClientConnected;
            Manager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
        if (Instance == this) Instance = null;
    }

    private static void OnClientConnected(ulong clientId)
    {
        ConnectionStatus = "Connected as " + PlayerName;
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (Manager != null && Manager.IsClient && clientId == Manager.LocalClientId)
        {
            ConnectionStatus = "Disconnected - check server";
            Manager.Shutdown();
        }
    }

    public void Connect()
    {
        if (string.IsNullOrWhiteSpace(nameInput)) nameInput = "Player";
        PlayerName = nameInput.Trim();
        if (PlayerName.Length > 24) PlayerName = PlayerName.Substring(0, 24);
        nameInput = PlayerName;

        if (Manager == null || Transport == null) return;

        string host = addressInput.Trim();
        ushort clientPort = ushort.TryParse(portInput, out ushort parsed) ? parsed : port;
        int colon = host.LastIndexOf(':');
        if (colon > 0 && colon < host.Length - 1 &&
            ushort.TryParse(host.Substring(colon + 1), out ushort embedded))
        {
            clientPort = embedded;
            host = host.Substring(0, colon);
        }

        Transport.SetConnectionData(host, clientPort);
        ConnectionStatus = "Connecting to " + host + ":" + clientPort + "...";
        Manager.StartClient();
    }

    public void CreateRoom()
    {
        CreateRoomServerRpc(new FixedString64Bytes(PlayerName));
    }

    public void JoinRoom(int roomId)
    {
        JoinRoomServerRpc(roomId, new FixedString64Bytes(PlayerName));
    }

    public void StartMatch()
    {
        int localRoom = LocalRoomId();
        if (localRoom >= 0) StartRoomServerRpc(localRoom);
    }

    [ServerRpc]
    private void CreateRoomServerRpc(FixedString64Bytes hostName, ServerRpcParams rpcParams = default)
    {
        int id = nextRoomId++;
        ulong hostClient = rpcParams.Receive.SenderClientId;

        rooms.Add(new RoomInfo
        {
            Id = id,
            HostClientId = (int)hostClient,
            HostName = hostName,
            PlayerCount = 1,
            Started = false,
        });
        roomMembers.Add(MemberEntry(id, hostName.ToString()));
        AssignRoom(hostClient, id);
    }

    [ServerRpc]
    private void JoinRoomServerRpc(int roomId, FixedString64Bytes playerName, ServerRpcParams rpcParams = default)
    {
        ulong clientId = rpcParams.Receive.SenderClientId;
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomInfo room = rooms[i];
            if (room.Id != roomId) continue;

            room.PlayerCount++;
            rooms[i] = room;
            roomMembers.Add(MemberEntry(roomId, playerName.ToString()));
            AssignRoom(clientId, roomId);
            return;
        }
    }

    [ServerRpc]
    private void StartRoomServerRpc(int roomId, ServerRpcParams rpcParams = default)
    {
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomInfo room = rooms[i];
            if (room.Id != roomId) continue;
            if (room.HostClientId != (int)rpcParams.Receive.SenderClientId) return;

            room.Started = true;
            rooms[i] = room;
            return;
        }
    }

    private static FixedString128Bytes MemberEntry(int roomId, string name)
    {
        return new FixedString128Bytes(roomId + ":" + name);
    }

    private static void AssignRoom(ulong clientId, int roomId)
    {
        if (Manager == null || !Manager.ConnectedClients.TryGetValue(clientId, out NetworkClient client)) return;
        JoystickCapsuleController controller = client.PlayerObject?.GetComponent<JoystickCapsuleController>();
        if (controller != null) controller.RoomId.Value = roomId;
    }

    private string LatencyText()
    {
        if (Manager != null && Manager.IsClient)
            return Transport.GetCurrentRtt(NetworkManager.ServerClientId) + " ms";
        return "connecting...";
    }

    private void OnGUI()
    {
#if !UNITY_SERVER
        if (Manager == null || !Manager.IsListening) DrawConnect();
        else if (LocalRoomId() < 0) DrawRoomBrowser();
        else if (!IsRoomStarted(LocalRoomId())) DrawRoomLobby();
        else DrawInGameStatus();

        DrawJoinMessages();
#endif
    }

    private void DrawConnect()
    {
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
        GUILayout.Label(ConnectionStatus, label);
        GUILayout.Space(8f);
        if (GUILayout.Button("Connect", button)) Connect();
        GUILayout.EndArea();
    }

    private void DrawRoomBrowser()
    {
        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 26 };
        GUIStyle button = new GUIStyle(GUI.skin.button) { fontSize = 26, fixedHeight = 50f };

        GUILayout.BeginArea(new Rect(20f, 20f, 760f, 720f), GUI.skin.box);
        GUILayout.Label("Available rooms", label);
        GUILayout.Label("Ping: " + LatencyText(), label);
        GUILayout.Space(10f);

        if (Rooms != null)
        {
            foreach (RoomInfo room in Rooms)
            {
                GUILayout.Label("Room " + room.Id + " - host " + room.HostName +
                                " - " + room.PlayerCount + " player(s)" + (room.Started ? " - IN GAME" : ""), label);
                if (RoomMembers != null)
                {
                    foreach (FixedString128Bytes entry in RoomMembers)
                    {
                        string text = entry.ToString();
                        if (text.StartsWith(room.Id + ":")) GUILayout.Label("   " + text.Substring(room.Id.ToString().Length + 1), label);
                    }
                }
                if (GUILayout.Button("Join room " + room.Id, button)) JoinRoom(room.Id);
                GUILayout.Space(8f);
            }
        }

        GUILayout.Space(10f);
        if (GUILayout.Button("Create Room", button)) CreateRoom();
        GUILayout.EndArea();
    }

    private void DrawRoomLobby()
    {
        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 26 };
        GUIStyle button = new GUIStyle(GUI.skin.button) { fontSize = 26, fixedHeight = 50f };
        int localRoom = LocalRoomId();

        GUILayout.BeginArea(new Rect(20f, 20f, 760f, 560f), GUI.skin.box);
        GUILayout.Label("Room " + localRoom, label);
        GUILayout.Label("Ping: " + LatencyText(), label);
        GUILayout.Label("Players:", label);

        if (RoomMembers != null)
        {
            foreach (FixedString128Bytes entry in RoomMembers)
            {
                string text = entry.ToString();
                if (text.StartsWith(localRoom + ":"))
                    GUILayout.Label("   " + text.Substring(localRoom.ToString().Length + 1), label);
            }
        }

        GUILayout.Space(10f);
        if (IsLocalRoomHost())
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
        GUIStyle style = new GUIStyle(GUI.skin.label) { fontSize = 26 };
        Rect rect = new Rect(Screen.width - 460f, 20f, 440f, JoinMessages.Count * 36f + 20f);
        GUILayout.BeginArea(rect);
        foreach (string message in JoinMessages) GUILayout.Label(message, style);
        GUILayout.EndArea();
    }
}
