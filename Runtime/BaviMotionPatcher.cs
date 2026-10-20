using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using VRC.SDKBase;

namespace Bavi.MotionPatcher
{
    /// <summary>
    /// Patches motions into a VRChat avatar's controllers and expressions menu, and lets recorded gestures drive its own
    /// gesture expressions. Put it anywhere on the avatar (the "Bavi Motion Patcher" prefab, or Add Component). When the
    /// avatar is built (upload, or entering Play mode), NDMF patches copies of the final controllers, after Modular Avatar
    /// and VRCFury have merged theirs and before Avatar Optimizer runs:
    /// <list type="bullet">
    /// <item>every transition, blend tree and motion time in FX that reads a gesture reads a mix instead: the real
    /// gesture, or the one a playing motion's FX clip carries (<see cref="BaviMotionParameters"/>) — basic 2-layer
    /// setups, ComboGesture and FaceEmo all work;</item>
    /// <item>up to <see cref="MaxMotions"/> motions on the menu (one synced int), each an FX clip and / or a humanoid body
    /// clip, with a Height dial that raises or lowers the playing body (a couch, a chair, a prop).</item>
    /// </list>
    /// Your assets are never changed, and the component is removed from the build (it is editor only).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Bavi/Bavi Motion Patcher")]
    public class BaviMotionPatcher : MonoBehaviour, IEditorOnly
    {
        /// <summary>One motion the menu can play.</summary>
        [Serializable]
        public class MotionSlot
        {
            [Tooltip("Its name in the menu.")]
            public string name;
            [Tooltip("The motion's FX clip: its face, objects and gestures (Bavi/Motion/Gesture* curves). Played in FX.")]
            public AnimationClip fx;
            [Tooltip("The motion's body clip (humanoid). Played in the Action layer, with tracking handed to the animation.")]
            public AnimationClip body;

            public bool IsSet => fx != null || body != null;
        }

        public const int MaxMotions = 8;

        [Tooltip("Patch the FX controller's gesture logic so a playing motion's gestures (Bavi/Motion/Gesture* parameters) drive it.")]
        public bool patchGestures = true;

        [Header("Motions on the menu")]
        [Tooltip("Up to 8 motions, each a menu toggle (one synced int: 8 bits).")]
        [FormerlySerializedAs("playbacks")]
        public List<MotionSlot> motions = new List<MotionSlot>();
        [Tooltip("Adds a sub menu to the expressions menu's top level (if there is room) with the motions and the Height dial.")]
        [FormerlySerializedAs("menuToggle")]
        public bool addMenu = true;
        [Tooltip("The sub menu's name.")]
        [FormerlySerializedAs("toggleName")]
        public string menuName = "Motions";

        [Header("Height while a motion plays")]
        [Tooltip("A Height dial (synced, 8 bits) that raises or lowers the playing body: lying on a couch, sitting on a chair or a prop. " +
                 "For where and which way it plays, stand and face there before starting it (it plays relative to you).")]
        public bool heightDial = true;
        [Tooltip("The Height dial's reach up and down, meters.")]
        [Range(0.1f, 2f)] public float heightRange = 1f;

        /// <summary>The motions to build (the set ones), at most <see cref="MaxMotions"/>.</summary>
        public List<MotionSlot> Motions
        {
            get
            {
                var list = new List<MotionSlot>();
                foreach (MotionSlot m in motions)
                {
                    if (m != null && m.IsSet && list.Count < MaxMotions) list.Add(m);
                }
                return list;
            }
        }

        public bool HasMotions => Motions.Count > 0;

        void OnValidate()
        {
            if (motions.Count > MaxMotions)
            {
                motions.RemoveRange(MaxMotions, motions.Count - MaxMotions);
            }
        }
    }
}
