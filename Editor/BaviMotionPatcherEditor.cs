using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Bavi.MotionPatcher.Editor
{
    [CustomEditor(typeof(BaviMotionPatcher))]
    public class BaviMotionPatcherEditor : UnityEditor.Editor
    {
        /// <summary>The prefab the GameObject menu adds (this package's own).</summary>
        public const string PrefabPath = "Packages/com.bavi.motion-patcher/Prefabs/Bavi Motion Patcher.prefab";

        static string _version;

        /// <summary>This package's version (package.json).</summary>
        public static string Version => _version ??= UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BaviMotionPatcherEditor).Assembly)?.version ?? "?";

        public override void OnInspectorGUI()
        {
            var player = (BaviMotionPatcher)target;
            EditorGUILayout.HelpBox(
                "Patches motions (up to 8) into the avatar's controllers and expressions menu, with a Height dial to fit the body to a " +
                "couch, a chair or a prop. A motion's FX clip can carry gestures as Bavi/Motion/Gesture* curves: the avatar's " +
                "own gesture expressions follow them while it plays, and the real controllers otherwise. Applied when the " +
                "avatar is built (upload or Play mode); your assets are not changed and this component is not uploaded.",
                MessageType.Info);
            DrawDefaultInspector();

            var descriptor = player.GetComponentInParent<VRCAvatarDescriptor>();
            if (descriptor == null)
            {
                EditorGUILayout.HelpBox("Put this on a VRChat avatar (anywhere under the object with the VRC Avatar Descriptor).", MessageType.Warning);
                Footer();
                return;
            }

            if (player.Motions.Any(m => m.fx == null))
            {
                EditorGUILayout.HelpBox("A motion without an FX clip plays only its body (gestures and face come from the FX clip).", MessageType.None);
            }
            if (player.motions.Count > BaviMotionPatcher.MaxMotions)
            {
                EditorGUILayout.HelpBox($"At most {BaviMotionPatcher.MaxMotions} motions: the rest aren't built.", MessageType.Warning);
            }
            Animator animator = descriptor.GetComponent<Animator>();
            Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (player.heightDial && (hips == null || hips.parent == null || hips.parent == descriptor.transform))
            {
                EditorGUILayout.HelpBox("The Height dial needs an Armature object above the hips (it moves it with a constraint): this avatar has none.", MessageType.Warning);
            }

            if (player.patchGestures)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Gesture logic in the avatar's FX", EditorStyles.boldLabel);
                AnimatorController fx = descriptor.baseAnimationLayers
                    .Where(l => l.type == VRCAvatarDescriptor.AnimLayerType.FX && !l.isDefault)
                    .Select(l => l.animatorController as AnimatorController)
                    .FirstOrDefault(c => c != null);
                List<(string layer, int uses)> found = BaviGesturePatcher.Scan(fx);
                if (found.Count == 0)
                {
                    EditorGUILayout.HelpBox(fx == null ? "No FX controller on the descriptor." : "Nothing in the FX controller reads gestures yet.", MessageType.None);
                }
                foreach ((string layer, int uses) in found)
                {
                    EditorGUILayout.LabelField(layer, $"{uses} place{(uses == 1 ? "" : "s")}");
                }
                EditorGUILayout.HelpBox("Layers merged at build (Modular Avatar, FaceEmo, VRCFury) are patched too; they show up here only after a build.", MessageType.None);
            }
            if (BaviMotionPatcherPlugin.LastReport.TryGetValue(descriptor.gameObject.name, out string last))
            {
                EditorGUILayout.LabelField("Last build", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(last, MessageType.None);
            }
            Footer();
        }

        static void Footer()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"Bavi Motion Patcher {Version}", EditorStyles.centeredGreyMiniLabel);
        }

        /// <summary>Adds the prefab under the selected avatar (Hierarchy right-click, or GameObject menu).</summary>
        [MenuItem("GameObject/Bavi/Bavi Motion Patcher", false, 10)]
        static void AddToAvatar(MenuCommand command)
        {
            var parent = (command.context as GameObject) ?? Selection.activeGameObject;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                // Imported somewhere else (e.g. under Assets): find it by name.
                string guid = AssetDatabase.FindAssets("\"Bavi Motion Patcher\" t:Prefab").FirstOrDefault();
                prefab = guid != null ? AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)) : null;
            }
            GameObject added = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab)
                : new GameObject("Bavi Motion Patcher", typeof(BaviMotionPatcher));
            if (parent != null)
            {
                VRCAvatarDescriptor avatar = parent.GetComponentInParent<VRCAvatarDescriptor>();
                GameObjectUtility.SetParentAndAlign(added, avatar != null ? avatar.gameObject : parent);
            }
            Undo.RegisterCreatedObjectUndo(added, "Add Bavi Motion Patcher");
            Selection.activeGameObject = added;
        }
    }
}
