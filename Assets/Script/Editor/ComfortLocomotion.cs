using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace InnerFrame.EditorTools
{
    /// <summary>
    /// Comfort locomotion on the shared XR Origin (XR Rig) prefab, so every scene that uses it gets it:
    ///  - thumbstick walk at 0.75 m/s (was 2.5, almost twice walking pace)
    ///  - right stick snaps 30 degrees per flick instead of turning smoothly at 60 deg/s (pull back = 180)
    ///  - XRI's Tunneling Vignette under the Main Camera: the view's edges dim while you walk or snap
    /// Smooth turning is the strongest VR-sickness trigger; snap turn and a moving-only vignette are the
    /// usual comfort defaults. A scene that overrides these on its rig instance (the Bedroom sets 1.25 m/s)
    /// keeps its own value. In a scene where the XR Origin is scaled (0.8 in the Gallery), the world speed
    /// is scaled with it, so it feels the same relative to your body.
    /// </summary>
    static class ComfortLocomotion
    {
        const float MoveSpeed = 0.75f;
        const float SnapTurnDegrees = 30f;

        const string RigPath = "Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";
        const string VignettePath = "Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/TunnelingVignette/TunnelingVignette.prefab";

        [MenuItem("Tools/InnerFrame/Apply Comfort Locomotion (0.75 m/s, 30° snap turn, vignette)")]
        static void Apply()
        {
            var vignettePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(VignettePath);
            if (vignettePrefab == null) { Debug.LogError($"[InnerFrame] {VignettePath} not found, nothing changed."); return; }

            var root = PrefabUtility.LoadPrefabContents(RigPath);
            try
            {
                var moves = root.GetComponentsInChildren<ContinuousMoveProvider>(true);
                foreach (var m in moves) m.moveSpeed = MoveSpeed;

                var snaps = root.GetComponentsInChildren<SnapTurnProvider>(true);
                foreach (var s in snaps) { s.turnAmount = SnapTurnDegrees; s.enableTurnAround = true; }

                // ControllerInputActionManager (Starter Assets sample script): which turn the stick drives.
                // Set through its serialized field so this script does not depend on the sample's assembly.
                int managers = 0;
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null || mb.GetType().Name != "ControllerInputActionManager") continue;
                    var so = new SerializedObject(mb);
                    var prop = so.FindProperty("m_SmoothTurnEnabled");
                    if (prop == null) continue;
                    prop.boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    managers++;
                }

                var cam = root.GetComponentsInChildren<Camera>(true).FirstOrDefault(c => c.CompareTag("MainCamera"))
                          ?? root.GetComponentInChildren<Camera>(true);
                if (cam == null) { Debug.LogError("[InnerFrame] No camera in the XR rig, nothing changed."); return; }

                var controller = cam.GetComponentInChildren<TunnelingVignetteController>(true);
                if (controller == null)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(vignettePrefab, cam.transform);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;
                    controller = go.GetComponent<TunnelingVignetteController>();
                }

                var providers = new List<LocomotionVignetteProvider>();
                foreach (var p in moves.Cast<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>().Concat(snaps))
                    providers.Add(new LocomotionVignetteProvider { locomotionProvider = p, enabled = true });
                controller.locomotionVignetteProviders = providers;
                EditorUtility.SetDirty(controller);

                PrefabUtility.SaveAsPrefabAsset(root, RigPath);
                Debug.Log($"[InnerFrame] {RigPath}: {moves.Length} move provider(s) at {MoveSpeed} m/s, {snaps.Length} snap turn(s) at {SnapTurnDegrees}°, " +
                          $"smooth turn off on {managers} controller(s), vignette on {providers.Count} provider(s) under {cam.name}.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>For batch mode: Unity -batchmode -quit -executeMethod InnerFrame.EditorTools.ComfortLocomotion.ApplyBatch</summary>
        public static void ApplyBatch() => Apply();
    }
}
