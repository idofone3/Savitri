# Multiplayer (Netcode for GameObjects)

The night joystick scene now uses Unity Netcode for GameObjects 2.14.0 with
Unity Transport 2.6.0 over UDP.

## What is in the scene

- `NetworkManager` GameObject with `UnityTransport` and `NetworkGameBootstrap`.
- Player prefab: `Assets/Prefabs/NetworkCapsulePlayer.prefab` with `NetworkObject`,
  `NetworkTransform`, first-person camera, and the Joystick Pack controller.
- On-screen jump button bottom-right; hold it to jump.
- On-client menu (`OnGUI`): enter a server address and choose **Host** or **Client**.

## Networking behaviour

- Dedicated-server builds start `NetworkManager.StartServer()` automatically via
  `UNITY_SERVER`.
- Port comes from `-port 7777` (or the bootstrap default `7777`).
- Clients connect to the playit.gg UDP address, not the Railway domain.
- Input and camera run only on the owning client; `NetworkTransform` replicates
  position and rotation to other clients.
- The scene `CapsulePlayer` is disabled at runtime; the network manager spawns
  the player prefab for each client.

## Builds

- Android client: existing `build-android.yml` (build settings include this scene).
- Linux dedicated server: `build-linux-server.yml` builds only
  `Assets/Scenes/NightJoystick_Scene.unity` via `DedicatedServerBuild.Perform()`.

## Lobby flow

1. Launch: enter **Name**, tunnel **address** and **port**.
2. **Start Game (host)** creates the lobby — the first player is the host.
3. Others click **Join** with the same tunnel address/port.
4. The lobby shows tunnel address, latency, status, and every joined player name.
5. The host clicks **Start Game** in the lobby — only then does gameplay begin.
6. Movement and look are gated until the host starts the match.

Standalone builds open in a resizable window at 1280×720.

## Connecting clients

Enter a **Name**, then:

- **Local test:** Host in one instance, **Join Local** (127.0.0.1:7777) in the other.
  The default address/port are the playit tunnel — use **Join** for Railway, not for a local host.
- **Deployed server:** leave Host alone. Enter the playit.gg UDP address and
  port from the Railway deployment (for example `dismissed-panel.tun.ply.gg`
  and `32091`), or paste `dismissed-panel.tun.ply.gg:32091` into the address
  field, then click **Client**.

Each connected player shows **"X joined"** on screen. Players spawn face to face
at `X = -1.25` and `X = +1.25`, look/movement is owner-authoritative, and the
other player's textured capsule is visible in realtime.

See `idofone3/Savitri-Dedicated-Server/DEPLOY_GUIDE.md` for Railway and playit.gg steps.

This is the networking foundation: player movement and jumping are synchronized.
Gameplay state (horror entities, collectibles, win conditions) still needs to be
converted to `NetworkVariable`/RPCs as a later phase.
