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

This is the networking foundation: player movement and jumping are synchronized.
Gameplay state (horror entities, collectibles, win conditions) still needs to be
converted to `NetworkVariable`/RPCs as a later phase.
