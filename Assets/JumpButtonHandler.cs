using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// On-screen jump button. Feeds the local player's held-jump state.
/// </summary>
public class JumpButtonHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public void OnPointerDown(PointerEventData eventData)
    {
        JoystickCapsuleController player = LocalPlayer();
        if (player != null) player.JumpHeld = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        JoystickCapsuleController player = LocalPlayer();
        if (player != null) player.JumpHeld = false;
    }

    private static JoystickCapsuleController LocalPlayer()
    {
        if (NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsClient ||
            NetworkManager.Singleton.LocalClient.PlayerObject == null)
            return null;

        return NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<JoystickCapsuleController>();
    }
}
