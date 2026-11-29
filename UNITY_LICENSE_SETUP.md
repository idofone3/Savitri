# Unity license for the Android APK build

`game-ci/unity-request-activation-file` is deprecated. GameCI v4 uses the `.ulf`
license file created locally by Unity Hub.

## Personal (free) license

1. Open Unity Hub, log in with the account that owns the Personal license.
2. Go to **Preferences → Licenses → Add → Get a free personal license** and
   complete activation. Even if a license already appears, click **Add** so the
   `.ulf` file is written.
3. Copy the file at `C:\ProgramData\Unity\Unity_lic.ulf` (Windows),
   `/Library/Application Support/Unity/Unity_lic.ulf` (macOS), or
   `~/.local/share/unity3d/Unity/Unity_lic.ulf` (Linux).
4. In the GitHub repo go to **Settings → Secrets and variables → Actions** and add:
   - `UNITY_LICENSE` — the entire contents of the `.ulf` file, XML included.
   - `UNITY_EMAIL` — the Unity account email.
   - `UNITY_PASSWORD` — the Unity account password.
5. Sign out of Unity Hub after copying the file so the Personal seat is released.
6. Re-run **Actions → Build Android APK → Run workflow**.

## Plus / Pro license

1. Get the serial from `https://id.unity.com/en/subscriptions`.
2. Return the license in Unity Hub before CI runs.
3. Add secrets `UNITY_SERIAL`, `UNITY_EMAIL`, `UNITY_PASSWORD`.
4. Re-run the build workflow.

Never commit the `.ulf`, serial, or credentials.
