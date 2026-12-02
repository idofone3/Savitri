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

## Room flow

1. Launch: enter **Name** and click **Connect**. Address/port default to the
   playit tunnel (`147.185.221.221:32091`). There is no local host mode.
2. **Room browser** lists every room with its host name, player count, member
   names, ping, and a **Join room N** button.
3. **Create Room** makes you host of a new room.
4. Players in a room see the member list. Only the host gets **Start Game**.
5. When the host clicks Start Game, only that room enters gameplay; movement
   and look unlock for that room's players.

Players in other rooms are hidden and spawned far away so rooms don't interfere.

Standalone builds open in a resizable window at 1280×720.

Each connected player shows **"X joined"** on screen. Players spawn face to face
at `X = -1.25` and `X = +1.25`, look/movement is owner-authoritative, and the
other player's textured capsule is visible in realtime.

See `idofone3/Savitri-Dedicated-Server/DEPLOY_GUIDE.md` for Railway and playit.gg steps.

This is the networking foundation: player movement and jumping are synchronized.
Gameplay state (horror entities, collectibles, win conditions) still needs to be
converted to `NetworkVariable`/RPCs as a later phase.
