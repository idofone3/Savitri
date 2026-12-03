using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UI-driven connection + room browser for the dedicated server.
/// Rooms are server-authoritative and replicated to every client.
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

    private static NetworkGameBootstrap Instance;
    private static NetworkGameBootstrap UiSource;
    private static bool serverAutoStarted;
    private static NetworkManager Manager;
    private static UnityTransport Transport;
    private static readonly List<string> JoinMessages = new List<string>();

    private readonly NetworkList<RoomInfo> rooms = new NetworkList<RoomInfo>();
    private readonly NetworkList<FixedString128Bytes> roomMembers = new NetworkList<FixedString128Bytes>();

    [Header("Network")]
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private GameObject roomStatePrefab;
    [SerializeField] private string address = "dismissed-panel.tun.ply.gg";
    [SerializeField] private ushort port = 32091;
    [SerializeField] private ushort serverPort = 7777;

    [Header("Panels")]
    [SerializeField] private GameObject connectPanel;
    [SerializeField] private GameObject roomBrowserPanel;
    [SerializeField] private GameObject roomLobbyPanel;
    [SerializeField] private GameObject hudPanel;

    [Header("Connect")]
    [SerializeField] private InputField nameField;
    [SerializeField] private InputField addressField;
    [SerializeField] private InputField portField;
    [SerializeField] private Button connectButton;
    [SerializeField] private Text connectStatusText;

    [Header("Room browser")]
    [SerializeField] private RectTransform roomListContainer;
    [SerializeField] private GameObject roomRowTemplate;
    [SerializeField] private Button createRoomButton;
    [SerializeField] private Text browserStatusText;

    [Header("Room lobby")]
    [SerializeField] private Text lobbyTitleText;
    [SerializeField] private Text lobbyPlayersText;
    [SerializeField] private Button startGameButton;
    [SerializeField] private GameObject waitingText;

    [Header("HUD")]
    [SerializeField] private Text hudText;

    private string roomSignature = string.Empty;
    private int nextRoomId = 1;

    public static void AddJoinMessage(string name)
    {
        string message = name + " joined";
        if (!JoinMessages.Contains(message)) JoinMessages.Add(message);
    }

    public static int LocalRoomId()
    {
        if (Manager == null || !Manager.IsClient || Manager.LocalClient == null ||
            Manager.LocalClient.PlayerObject == null) return -1;

        JoystickCapsuleController controller = Manager.LocalClient.PlayerObject.GetComponent<JoystickCapsuleController>();
        return controller == null ? -1 : controller.RoomId.Value;
    }

    public static bool IsRoomStarted(int roomId)
    {
        if (Instance == null || roomId < 0) return false;
        foreach (RoomInfo room in Instance.rooms)
            if (room.Id == roomId) return room.Started;
        return false;
    }

    public static bool IsLocalRoomHost()
    {
        int localRoom = LocalRoomId();
        if (Manager == null || Instance == null || localRoom < 0) return false;

        foreach (RoomInfo room in Instance.rooms)
        {
            if (room.Id != localRoom) continue;
            return room.HostClientId == (int)Manager.LocalClientId;
        }
        return false;
    }

    public static bool SameRoom(int other) => LocalRoomId() == other;

    public override void OnNetworkSpawn()
    {
        Instance = this;
        EnsureUi();
    }

    private void EnsureUi()
    {
        if (connectButton != null) return;

        NetworkGameBootstrap source = UiSource;
        if (source == null || source == this || source.connectButton == null)
        {
            foreach (NetworkGameBootstrap candidate in Resources.FindObjectsOfTypeAll<NetworkGameBootstrap>())
            {
                if (candidate != this && candidate.connectButton != null)
                {
                    source = candidate;
                    UiSource = candidate;
                    break;
                }
            }
        }

        if (source == null || source.connectButton == null) return;

        CopyUiFrom(source);
        WireButton(connectButton, Connect);
        WireButton(createRoomButton, CreateRoom);
        WireButton(startGameButton, StartMatch);
        ShowOnly(connectPanel);
        Debug.Log("NetworkGameBootstrap: UI references restored on spawned copy.");
    }

    private void CopyUiFrom(NetworkGameBootstrap source)
    {
        connectPanel = source.connectPanel;
        roomBrowserPanel = source.roomBrowserPanel;
        roomLobbyPanel = source.roomLobbyPanel;
        hudPanel = source.hudPanel;
        nameField = source.nameField;
        addressField = source.addressField;
        portField = source.portField;
        connectButton = source.connectButton;
        connectStatusText = source.connectStatusText;
        roomListContainer = source.roomListContainer;
        roomRowTemplate = source.roomRowTemplate;
        createRoomButton = source.createRoomButton;
        browserStatusText = source.browserStatusText;
        lobbyTitleText = source.lobbyTitleText;
        lobbyPlayersText = source.lobbyPlayersText;
        startGameButton = source.startGameButton;
        waitingText = source.waitingText;
        hudText = source.hudText;
    }

    private void Awake()
    {
        Instance = this;
        if (connectButton != null && UiSource == null) UiSource = this;
        Manager = NetworkManager.Singleton;
        Transport = Manager != null ? Manager.GetComponent<UnityTransport>() : null;

        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "-port", StringComparison.OrdinalIgnoreCase) &&
                ushort.TryParse(args[i + 1], out ushort parsed))
            {
                serverPort = parsed;
            }
        }
    }

    private void Start()
    {
        if (Manager == null) Manager = NetworkManager.Singleton;
        if (Manager != null)
        {
            Manager.OnClientConnectedCallback += OnClientConnected;
            Manager.OnClientDisconnectCallback += OnClientDisconnected;
            if (Manager.NetworkConfig != null)
            {
                if (Transport != null) Manager.NetworkConfig.NetworkTransport = Transport;
                if (playerPrefab != null) Manager.NetworkConfig.PlayerPrefab = playerPrefab;

                if (roomStatePrefab != null && Manager.NetworkConfig.Prefabs != null)
                {
                    bool registered = false;
                    foreach (NetworkPrefab entry in Manager.NetworkConfig.Prefabs.Prefabs)
                    {
                        if (entry.Prefab == roomStatePrefab) { registered = true; break; }
                    }
                    if (!registered)
                        Manager.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = roomStatePrefab });
                }
            }
        }

        WireButton(connectButton, Connect);
        WireButton(createRoomButton, CreateRoom);
        WireButton(startGameButton, StartMatch);

        SetText(nameField, "Player");
        SetText(addressField, address);
        SetText(portField, port.ToString());

#if UNITY_SERVER
        if (!serverAutoStarted && Manager != null && !Manager.IsServer && !Manager.IsListening)
        {
            serverAutoStarted = true;
            StartServer();
        }
#endif

        ShowOnly(connectPanel);
    }

    private static void WireButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null) return;
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
    }

    private static void SetText(InputField field, string value)
    {
        if (field != null) field.text = value;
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

    private void Update()
    {
        if (!IsSpawned) return;
        if (connectButton == null)
        {
            EnsureUi();
            if (connectButton == null) return;
        }
        if (Manager == null || !Manager.IsListening)
        {
            ShowOnly(connectPanel);
            if (connectStatusText != null) connectStatusText.text = ConnectionStatus;
            return;
        }

        if (Manager.IsClient && Manager.IsConnectedClient)
            ConnectionStatus = "Connected as " + PlayerName;

        int localRoom = LocalRoomId();
        if (localRoom < 0)
        {
            ShowOnly(roomBrowserPanel);
            RefreshRoomList();
            if (browserStatusText != null) browserStatusText.text = ConnectionStatus + "   |   Ping: " + LatencyText();
            return;
        }

        if (!IsRoomStarted(localRoom))
        {
            ShowOnly(roomLobbyPanel);
            RefreshRoomLobby(localRoom);
            return;
        }

        ShowOnly(hudPanel);
        if (hudText != null) hudText.text = ConnectionStatus + "   |   Room " + localRoom + "   |   Ping: " + LatencyText();
    }

    private void ShowOnly(GameObject active)
    {
        SetActive(connectPanel, active == connectPanel);
        SetActive(roomBrowserPanel, active == roomBrowserPanel);
        SetActive(roomLobbyPanel, active == roomLobbyPanel);
        SetActive(hudPanel, active == hudPanel);
    }

    private static void SetActive(GameObject target, bool value)
    {
        if (target != null && target.activeSelf != value) target.SetActive(value);
    }

    private void RefreshRoomList()
    {
        if (roomListContainer == null || roomRowTemplate == null) return;

        string signature = rooms.Count.ToString();
        foreach (RoomInfo room in rooms)
            signature += "|" + room.Id + ":" + room.HostName + ":" + room.PlayerCount + ":" + room.Started;

        if (signature == roomSignature) return;
        roomSignature = signature;

        foreach (Transform child in roomListContainer)
            if (child.name.StartsWith("RoomRow")) Destroy(child.gameObject);

        foreach (RoomInfo room in rooms)
        {
            GameObject row = Instantiate(roomRowTemplate, roomListContainer);
            row.name = "RoomRow_" + room.Id;
            row.SetActive(true);

            Text label = row.GetComponentInChildren<Text>();
            if (label != null)
            {
                string status = room.Started ? "  [IN GAME]" : "";
                label.text = "Room " + room.Id + "  |  Host: " + room.HostName +
                             "  |  " + room.PlayerCount + " player(s)" + status + "\n" + Members(room.Id);
            }

            Button join = row.GetComponentInChildren<Button>();
            if (join != null)
            {
                int captured = room.Id;
                join.onClick.RemoveAllListeners();
                join.onClick.AddListener(() => JoinRoom(captured));
            }
        }
    }

    private string Members(int roomId)
    {
        string result = "";
        foreach (FixedString128Bytes entry in roomMembers)
        {
            string text = entry.ToString();
            string prefix = roomId + ":";
            if (text.StartsWith(prefix)) result += "   - " + text.Substring(prefix.Length) + "\n";
        }
        return result.TrimEnd('\n');
    }

    private void RefreshRoomLobby(int roomId)
    {
        if (lobbyTitleText != null) lobbyTitleText.text = "Room " + roomId;
        if (lobbyPlayersText != null) lobbyPlayersText.text = "Players:\n" + Members(roomId);
        if (startGameButton != null) startGameButton.gameObject.SetActive(IsLocalRoomHost());
        if (waitingText != null) waitingText.SetActive(!IsLocalRoomHost());
    }

    public void StartServer()
    {
        if (Manager == null || Transport == null) return;
        if (Manager.IsServer || Manager.IsListening) return;
        Transport.SetConnectionData("0.0.0.0", serverPort);
        ConnectionStatus = "Server listening on UDP " + serverPort;
        Manager.StartServer();
        if (roomStatePrefab != null)
        {
            NetworkObject roomObject = roomStatePrefab.GetComponent<NetworkObject>();
            if (roomObject != null) Manager.SpawnManager.InstantiateAndSpawn(roomObject);
        }
        Debug.Log("NetworkGameBootstrap: server listening on UDP " + serverPort +
                  ", room state spawned=" + (roomStatePrefab != null));
    }

    public void Connect()
    {
        string name = nameField != null && !string.IsNullOrWhiteSpace(nameField.text) ? nameField.text.Trim() : "Player";
        if (name.Length > 24) name = name.Substring(0, 24);
        PlayerName = name;
        ConnectionStatus = "Connecting...";
        if (connectStatusText != null) connectStatusText.text = ConnectionStatus;

        Debug.Log("NetworkGameBootstrap: Connect clicked -> " + addressInput() + ":" + portInputValue() +
                  " | manager=" + (Manager != null) + " | transport=" + (Transport != null));

        if (Manager == null || Transport == null) return;

        string host = addressInput();
        ushort clientPort = portInputValue();
        int colon = host.LastIndexOf(':');
        if (colon > 0 && colon < host.Length - 1 && ushort.TryParse(host.Substring(colon + 1), out ushort embedded))
        {
            clientPort = embedded;
            host = host.Substring(0, colon);
        }

        ConnectionStatus = "Connecting to " + host + ":" + clientPort + "...";

        if (Manager.IsListening)
        {
            if (Manager.IsConnectedClient)
            {
                ConnectionStatus = "Already connected as " + PlayerName;
                return;
            }

            StartCoroutine(RestartClient(host, clientPort));
            return;
        }

        Transport.SetConnectionData(host, clientPort);
        Manager.StartClient();
    }

    private IEnumerator RestartClient(string host, ushort clientPort)
    {
        ConnectionStatus = "Resetting previous connection...";
        Manager.Shutdown();

        float elapsed = 0f;
        while (Manager.IsListening && elapsed < 5f)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (Manager.IsListening)
        {
            ConnectionStatus = "Could not reset connection - try again";
            yield break;
        }

        Transport.SetConnectionData(host, clientPort);
        Manager.StartClient();
    }

    private string addressInput() => addressField != null && !string.IsNullOrWhiteSpace(addressField.text)
        ? addressField.text.Trim() : address;

    private ushort portInputValue()
    {
        if (portField != null && ushort.TryParse(portField.text.Trim(), out ushort parsed)) return parsed;
        return port;
    }

    public void CreateRoom() => CreateRoomServerRpc(new FixedString64Bytes(PlayerName));

    public void JoinRoom(int roomId) => JoinRoomServerRpc(roomId, new FixedString64Bytes(PlayerName));

    public void StartMatch()
    {
        int localRoom = LocalRoomId();
        if (localRoom >= 0) StartRoomServerRpc(localRoom);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void CreateRoomServerRpc(FixedString64Bytes hostName, RpcParams rpcParams = default)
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

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void JoinRoomServerRpc(int roomId, FixedString64Bytes playerName, RpcParams rpcParams = default)
    {
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomInfo room = rooms[i];
            if (room.Id != roomId) continue;

            room.PlayerCount++;
            rooms[i] = room;
            roomMembers.Add(MemberEntry(roomId, playerName.ToString()));
            AssignRoom(rpcParams.Receive.SenderClientId, roomId);
            return;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void StartRoomServerRpc(int roomId, RpcParams rpcParams = default)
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

    private static FixedString128Bytes MemberEntry(int roomId, string name) =>
        new FixedString128Bytes(roomId + ":" + name);

    private static void AssignRoom(ulong clientId, int roomId)
    {
        if (Manager == null || !Manager.ConnectedClients.TryGetValue(clientId, out NetworkClient client)) return;
        JoystickCapsuleController controller = client.PlayerObject?.GetComponent<JoystickCapsuleController>();
        if (controller != null) controller.RoomId.Value = roomId;
    }

    private string LatencyText()
    {
        if (Manager != null && Manager.IsClient && Transport != null)
            return Transport.GetCurrentRtt(NetworkManager.ServerClientId) + " ms";
        return "-- ms";
    }
}
