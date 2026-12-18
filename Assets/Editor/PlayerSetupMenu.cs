#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click setup for the first-person player in CS423_Project.
///
/// What it does:
///   1. Finds the existing "Player" object (creates one if missing).
///   2. Adds and configures a CharacterController.
///   3. Adds the FirstPersonController script.
///   4. Reparents the main Camera under the Player as the "eyes" and binds
///      the controller's camera reference.
///
/// Usage: top menu -> CS423 -> Setup First-Person Player, then save the scene.
/// </summary>
public static class PlayerSetupMenu
{
    private const string PlayerName = "Player";

    [MenuItem("CS423/Setup First-Person Player")]
    public static void SetupFirstPersonPlayer()
    {
        // 1. Locate the existing Player object, or create one if it is missing.
        GameObject player = GameObject.Find(PlayerName);
        if (player == null)
        {
            player = new GameObject(PlayerName);
            player.transform.position = new Vector3(3.85f, 1.7f, -1.46f);
            Debug.Log("[PlayerSetup] Created a new Player object.");
        }

        // 2. Add / configure the CharacterController (capsule collision + ground check).
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc == null)
        {
            cc = player.AddComponent<CharacterController>();
        }
        cc.height = 1.8f;
        cc.radius = 0.3f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.skinWidth = 0.08f;
        cc.slopeLimit = 45f;
        cc.stepOffset = 0.3f;

        // 3. Add the first-person controller script (WASD + mouse look).
        FirstPersonController controller = player.GetComponent<FirstPersonController>();
        if (controller == null)
        {
            controller = player.AddComponent<FirstPersonController>();
        }

        // 4. Attach the main camera as a child of the player (the player's eyes).
        Camera cam = Camera.main;
        if (cam == null)
        {
            cam = Object.FindAnyObjectByType<Camera>();
        }

        if (cam != null)
        {
            // Reparent while keeping world placement, then reset local pose to eye height.
            cam.transform.SetParent(player.transform);
            cam.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            cam.transform.localRotation = Quaternion.identity;

            // Bind the serialized cameraTransform field explicitly via SerializedObject.
            SerializedObject so = new SerializedObject(controller);
            SerializedProperty prop = so.FindProperty("cameraTransform");
            if (prop != null)
            {
                prop.objectReferenceValue = cam.transform;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        else
        {
            Debug.LogWarning("[PlayerSetup] No Camera found in the scene. Add a Camera and run this menu again.");
        }

        // Mark objects dirty so the changes are saved with the scene.
        EditorUtility.SetDirty(player);
        if (cam != null)
        {
            EditorUtility.SetDirty(cam.gameObject);
        }

        Debug.Log("[PlayerSetup] First-person player ready: camera is now a child of Player.");
    }
}
#endif
