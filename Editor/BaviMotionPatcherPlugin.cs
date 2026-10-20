#nullable enable

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDKBase;
using Bavi.MotionPatcher.Editor;

[assembly: ExportsPlugin(typeof(BaviMotionPatcherPlugin))]

namespace Bavi.MotionPatcher.Editor
{
    /// <summary>
    /// Builds the Bavi Motion Patcher into the avatar (NDMF): early in the Optimizing phase, so it sees the final FX
    /// (after Modular Avatar, FaceEmo and VRCFury merged theirs) and runs before Avatar Optimizer.
    /// </summary>
    [RunsOnAllPlatforms]
    public class BaviMotionPatcherPlugin : Plugin<BaviMotionPatcherPlugin>
    {
        public override string QualifiedName => "com.bavi.motion-patcher";
        public override string DisplayName => "Bavi Motion Patcher";

        /// <summary>The last build's result per avatar (shown in the inspector).</summary>
        public static readonly Dictionary<string, string> LastReport = new Dictionary<string, string>();

        protected override void Configure()
        {
            InPhase(BuildPhase.Optimizing)
                .BeforePlugin("com.anatawa12.avatar-optimizer")
                .WithRequiredExtension(typeof(AnimatorServicesContext), seq => seq.Run("Patch gestures and add motions", Apply));
        }

        static void Apply(BuildContext ctx)
        {
            BaviMotionPatcher[] inputs = ctx.AvatarRootObject.GetComponentsInChildren<BaviMotionPatcher>(true);
            if (inputs.Length == 0)
            {
                return;
            }
            BaviMotionPatcher input = inputs[0];
            VirtualControllerContext controllers = ctx.Extension<AnimatorServicesContext>().ControllerContext;
            var notes = new List<string>();
            controllers.Controllers.TryGetValue(VRCAvatarDescriptor.AnimLayerType.FX, out VirtualAnimatorController? fx);
            if (fx == null)
            {
                notes.Add("the avatar has no FX controller");
            }
            else if (input.patchGestures)
            {
                notes.Add(BaviGesturePatcher.Patch(fx).ToString());
            }
            if (input.HasMotions && fx != null)
            {
                controllers.Controllers.TryGetValue(VRCAvatarDescriptor.AnimLayerType.Action, out VirtualAnimatorController? action);
                notes.AddRange(BaviMotionBuilder.Add(ctx, input, fx, action));
            }
            string report = string.Join("; ", notes);
            LastReport[ctx.AvatarRootObject.name.Replace("(Clone)", "").Trim()] = report;
            Debug.Log($"[Bavi Motion Patcher] {ctx.AvatarRootObject.name}: {report}");
            foreach (BaviMotionPatcher i in inputs)
            {
                Object.DestroyImmediate(i);
            }
        }
    }

    /// <summary>
    /// The menu's motions: up to 8, chosen by one synced int (the FX clip in FX, the body clip in Action), and a dial
    /// that raises or lowers the playing body (a VRChat parent constraint on the Armature, after the Animator, so it moves whatever
    /// the motion poses: height for a couch, a chair or a prop).
    /// </summary>
    static class BaviMotionBuilder
    {
        static AnimatorCondition Slot(AnimatorConditionMode mode, float value) => new AnimatorCondition
        {
            parameter = BaviMotionParameters.Slot,
            mode = mode,
            threshold = value,
        };

        static void Declare(VirtualAnimatorController c, string name, AnimatorControllerParameterType type, float value = 0f)
        {
            if (!c.Parameters.ContainsKey(name))
            {
                c.SetParameter(name, new AnimatorControllerParameter { name = name, type = type, defaultFloat = value, defaultInt = (int)value });
            }
        }

        static VirtualStateTransition Any(VirtualState to, float duration, params AnimatorCondition[] conditions)
        {
            VirtualStateTransition t = BaviGesturePatcher.Immediate(to, conditions);
            t.Duration = duration;
            return t;
        }

        public static IEnumerable<string> Add(BuildContext ctx, BaviMotionPatcher input, VirtualAnimatorController fx, VirtualAnimatorController? action)
        {
            List<BaviMotionPatcher.MotionSlot> motions = input.Motions;
            VirtualControllerContext context = ctx.Extension<AnimatorServicesContext>().ControllerContext;
            Declare(fx, BaviMotionParameters.Slot, AnimatorControllerParameterType.Int);

            // Nothing plays: the motion's floats are 0 (in the patch's input layer, underneath the playing one).
            VirtualClip zeros = VirtualClip.Create("Bavi motion off");
            foreach (string p in new[] { BaviMotionParameters.Playing, BaviMotionParameters.GestureLeft, BaviMotionParameters.GestureRight, BaviMotionParameters.GestureLeftWeight, BaviMotionParameters.GestureRightWeight })
            {
                Declare(fx, p, AnimatorControllerParameterType.Float);
                zeros.SetFloatCurve("", typeof(Animator), p, AnimationCurve.Constant(0f, 1f / 60f, 0f));
            }
            BaviGesturePatcher.AddInput(fx, zeros);

            // FX: one state per motion; weight 0 unless one with an FX clip plays (it never touches the face otherwise).
            if (motions.Any(p => p.fx != null))
            {
                VirtualLayer layer = fx.AddLayer(LayerPriority.Default, "Bavi Motion");
                layer.DefaultWeight = 0f;
                VirtualStateMachine sm = layer.StateMachine!;
                VirtualState off = sm.AddState("Off", null, new Vector3(300f, 0f, 0f));
                off.WriteDefaultValues = true;
                off.Behaviours = ImmutableList.Create<StateMachineBehaviour>(LayerWeight(VRC_AnimatorLayerControl.BlendableLayer.FX, layer, 0f));
                var any = ImmutableList.CreateBuilder<VirtualStateTransition>();
                for (int i = 0; i < motions.Count; i++)
                {
                    BaviMotionPatcher.MotionSlot p = motions[i];
                    VirtualState s = sm.AddState($"{i + 1} {p.name}", p.fx != null ? context.Clone(p.fx) : null, new Vector3(550f, i * 60f, 0f));
                    s.WriteDefaultValues = true;
                    s.Behaviours = ImmutableList.Create<StateMachineBehaviour>(LayerWeight(VRC_AnimatorLayerControl.BlendableLayer.FX, layer, p.fx != null ? 1f : 0f));
                    any.Add(Any(s, 0f, Slot(AnimatorConditionMode.Equals, i + 1)));
                }
                any.Add(Any(off, 0f, Slot(AnimatorConditionMode.Less, 1f)));
                any.Add(Any(off, 0f, Slot(AnimatorConditionMode.Greater, motions.Count)));
                sm.AnyStateTransitions = any.ToImmutable();
                sm.DefaultState = off;
            }

            var bodies = Enumerable.Range(0, motions.Count).Where(i => motions[i].body != null).ToList();
            if (bodies.Count > 0)
            {
                if (action == null)
                {
                    yield return "no Action controller: the body clips are not added";
                }
                else
                {
                    AddAction(action, context, motions, bodies);
                    foreach (string note in AddPlacement(ctx, input, fx, motions, bodies))
                    {
                        yield return note;
                    }
                }
            }

            if (input.addMenu)
            {
                foreach (string note in AddMenu(ctx, input, motions))
                {
                    yield return note;
                }
            }
            yield return $"{motions.Count} motion{(motions.Count == 1 ? "" : "s")} on the menu ({motions.Count(p => p.fx != null)} with FX, {bodies.Count} with a body)";
        }

        /// <summary>
        /// The body clips in an Action layer of their own: weight 0 unless one plays (an idle Write-Defaults-off layer holds
        /// the humanoid's default crouch and would cover GoGoLoco, emotes and AFK whenever the Action layer is up).
        /// </summary>
        static void AddAction(VirtualAnimatorController action, VirtualControllerContext context, List<BaviMotionPatcher.MotionSlot> motions, List<int> bodies)
        {
            Declare(action, BaviMotionParameters.Slot, AnimatorControllerParameterType.Int);
            VirtualLayer layer = action.AddLayer(LayerPriority.Default, "Bavi Motion");
            layer.DefaultWeight = 0f;
            VirtualStateMachine sm = layer.StateMachine!;
            VirtualState off = sm.AddState("Off", null, new Vector3(300f, 0f, 0f));
            // Holds the last pose while the Action layer fades out, then lets go.
            VirtualClip fade = VirtualClip.Create("Bavi motion fade out");
            fade.SetFloatCurve("", typeof(Animator), FadeParameter, AnimationCurve.Constant(0f, FadeOut, 0f));
            Declare(action, FadeParameter, AnimatorControllerParameterType.Float);
            VirtualState stop = sm.AddState("Stop", fade, new Vector3(300f, 120f, 0f));
            off.WriteDefaultValues = stop.WriteDefaultValues = false;
            off.Behaviours = ImmutableList.Create<StateMachineBehaviour>(LayerWeight(VRC_AnimatorLayerControl.BlendableLayer.Action, layer, 0f));
            stop.Behaviours = ImmutableList.Create<StateMachineBehaviour>(ActionWeight(0f), Tracking(VRC_AnimatorTrackingControl.TrackingType.Tracking));
            VirtualStateTransition back = BaviGesturePatcher.Immediate(off);
            back.ExitTime = 1f;
            stop.Transitions = ImmutableList.Create(back);

            // Any motion with a body starts from wherever the layer is (another one cross-fades); nothing, or one
            // without a body, stops it.
            var stopWhen = new List<AnimatorCondition[]> { new[] { Slot(AnimatorConditionMode.Less, 1f) }, new[] { Slot(AnimatorConditionMode.Greater, motions.Count) } };
            for (int i = 0; i < motions.Count; i++)
            {
                if (!bodies.Contains(i)) stopWhen.Add(new[] { Slot(AnimatorConditionMode.Equals, i + 1) });
            }
            var any = ImmutableList.CreateBuilder<VirtualStateTransition>();
            foreach (int i in bodies)
            {
                VirtualState s = sm.AddState($"{i + 1} {motions[i].name}", context.Clone(motions[i].body), new Vector3(550f, i * 60f, 0f));
                s.WriteDefaultValues = false;
                s.Behaviours = ImmutableList.Create<StateMachineBehaviour>(
                    LayerWeight(VRC_AnimatorLayerControl.BlendableLayer.Action, layer, 1f), ActionWeight(1f), Tracking(VRC_AnimatorTrackingControl.TrackingType.Animation));
                s.Transitions = stopWhen.Select(c => BaviGesturePatcher.Immediate(stop, c)).ToImmutableList();
                any.Add(Any(s, FadeOut, Slot(AnimatorConditionMode.Equals, i + 1)));
            }
            sm.AnyStateTransitions = any.ToImmutable();
            sm.DefaultState = off;
        }

        /// <summary>
        /// The Height dial: a VRChat parent constraint on the Armature (the hips' parent), its source an "Bavi Motion Height"
        /// object the dial moves, at weight 1 only while a motion with a body plays. Constraints run after the
        /// Animator, so the whole pose moves (animating the Armature itself doesn't: the humanoid places the hips relative
        /// to the avatar root).
        /// </summary>
        static IEnumerable<string> AddPlacement(BuildContext ctx, BaviMotionPatcher input, VirtualAnimatorController fx, List<BaviMotionPatcher.MotionSlot> motions, List<int> bodies)
        {
            if (!input.heightDial)
            {
                yield break;
            }
            GameObject root = ctx.AvatarRootObject;
            Animator animator = root.GetComponent<Animator>();
            Transform? hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            Transform? armature = hips != null ? hips.parent : null;
            if (armature == null || armature == root.transform)
            {
                yield return "no Armature object above the hips: no Height dial";
                yield break;
            }

            var placement = new GameObject("Bavi Motion Height").transform;
            placement.SetParent(root.transform, false);
            var constraint = armature.gameObject.AddComponent<VRCParentConstraint>();
            Vector3 position = root.transform.InverseTransformPoint(armature.position);
            Quaternion rotation = Quaternion.Inverse(root.transform.rotation) * armature.rotation;
            constraint.Sources.Add(new VRCConstraintSource
            {
                Weight = 1f,
                SourceTransform = placement,
                ParentPositionOffset = position,
                ParentRotationOffset = rotation.eulerAngles,
            });
            constraint.GlobalWeight = 0f;
            constraint.IsActive = true;
            constraint.Locked = true;

            string armaturePath = AnimationUtility.CalculateTransformPath(armature, root.transform);
            string placementPath = AnimationUtility.CalculateTransformPath(placement, root.transform);
            EditorCurveBinding weight = AnimationUtility.GetAnimatableBindings(armature.gameObject, root)
                .FirstOrDefault(b => b.type == typeof(VRCParentConstraint) && b.propertyName.EndsWith("GlobalWeight"));
            if (weight.type == null)
            {
                yield return "the constraint's weight can't be animated: no Height dial";
                Object.DestroyImmediate(constraint);
                Object.DestroyImmediate(placement.gameObject);
                yield break;
            }

            // Meters in the avatar root's space (the placement object is its child).
            float unit = 1f / Mathf.Max(root.transform.lossyScale.y, 1e-4f);
            var dials = new List<(string parameter, string property, float range)>();
            if (input.heightDial) dials.Add((BaviMotionParameters.Height, "m_LocalPosition.y", input.heightRange * unit));
            const string one = BaviMotionParameters.One;
            Declare(fx, one, AnimatorControllerParameterType.Float, 1f);
            foreach (var d in dials)
            {
                Declare(fx, d.parameter, AnimatorControllerParameterType.Float, 0.5f);
            }

            // On: the constraint's weight 1, each dial a 1D tree from -range to +range (a direct tree adds them up).
            VirtualClip Clip(string name, string path, System.Type type, string property, float value)
            {
                VirtualClip c = VirtualClip.Create(name);
                c.SetFloatCurve(path, type, property, AnimationCurve.Constant(0f, 1f / 60f, value));
                return c;
            }
            VirtualBlendTree on = VirtualBlendTree.Create("Bavi height");
            on.BlendType = BlendTreeType.Direct;
            on.NormalizedBlendValues = false;
            var children = ImmutableList.CreateBuilder<VirtualBlendTree.VirtualChildMotion>();
            children.Add(new VirtualBlendTree.VirtualChildMotion { DirectBlendParameter = one, Motion = Clip("Bavi height on", armaturePath, typeof(VRCParentConstraint), weight.propertyName, 1f) });
            foreach (var d in dials)
            {
                VirtualBlendTree dial = VirtualBlendTree.Create($"Bavi {d.parameter}");
                dial.BlendType = BlendTreeType.Simple1D;
                dial.BlendParameter = d.parameter;
                dial.UseAutomaticThresholds = false;
                dial.Children = ImmutableList.Create(
                    new VirtualBlendTree.VirtualChildMotion { Threshold = 0f, Motion = Clip($"{d.parameter} -", placementPath, typeof(Transform), d.property, -d.range) },
                    new VirtualBlendTree.VirtualChildMotion { Threshold = 1f, Motion = Clip($"{d.parameter} +", placementPath, typeof(Transform), d.property, d.range) });
                children.Add(new VirtualBlendTree.VirtualChildMotion { DirectBlendParameter = one, Motion = dial });
            }
            on.Children = children.ToImmutable();

            // Off (WD on): the constraint's weight and the placement back to their defaults (0, where they were).
            VirtualLayer layer = fx.AddLayer(LayerPriority.Default, "Bavi Motion Height");
            layer.DefaultWeight = 1f;
            VirtualStateMachine sm = layer.StateMachine!;
            VirtualState off = sm.AddState("Off", Clip("Bavi height off", armaturePath, typeof(VRCParentConstraint), weight.propertyName, 0f), new Vector3(300f, 0f, 0f));
            VirtualState placed = sm.AddState("Placed", on, new Vector3(300f, 100f, 0f));
            off.WriteDefaultValues = placed.WriteDefaultValues = true;
            var any = ImmutableList.CreateBuilder<VirtualStateTransition>();
            foreach (int i in bodies)
            {
                any.Add(Any(placed, 0f, Slot(AnimatorConditionMode.Equals, i + 1)));
            }
            any.Add(Any(off, 0f, Slot(AnimatorConditionMode.Less, 1f)));
            any.Add(Any(off, 0f, Slot(AnimatorConditionMode.Greater, motions.Count)));
            for (int i = 0; i < motions.Count; i++)
            {
                if (!bodies.Contains(i)) any.Add(Any(off, 0f, Slot(AnimatorConditionMode.Equals, i + 1)));
            }
            sm.AnyStateTransitions = any.ToImmutable();
            sm.DefaultState = off;
            yield return "Height dial";
        }

        const string FadeParameter = BaviMotionParameters.Fade;
        /// <summary>How long the Action layer fades in and out when a motion starts and stops (seconds).</summary>
        const float FadeOut = 0.3f;

        static VRCAnimatorLayerControl LayerWeight(VRC_AnimatorLayerControl.BlendableLayer playable, VirtualLayer layer, float weight)
        {
            var b = ScriptableObject.CreateInstance<VRCAnimatorLayerControl>();
            b.playable = playable;
            b.layer = layer.VirtualLayerIndex;
            b.goalWeight = weight;
            b.blendDuration = 0f;
            return b;
        }

        static VRCPlayableLayerControl ActionWeight(float weight)
        {
            var b = ScriptableObject.CreateInstance<VRCPlayableLayerControl>();
            b.layer = VRC_PlayableLayerControl.BlendableLayer.Action;
            b.goalWeight = weight;
            b.blendDuration = FadeOut;
            return b;
        }

        /// <summary>Body and fingers to the animation (or back); eyes and mouth stay with VRChat.</summary>
        static VRCAnimatorTrackingControl Tracking(VRC_AnimatorTrackingControl.TrackingType type)
        {
            var b = ScriptableObject.CreateInstance<VRCAnimatorTrackingControl>();
            b.trackingHead = b.trackingLeftHand = b.trackingRightHand = b.trackingHip = type;
            b.trackingLeftFoot = b.trackingRightFoot = b.trackingLeftFingers = b.trackingRightFingers = type;
            b.trackingEyes = b.trackingMouth = VRC_AnimatorTrackingControl.TrackingType.NoChange;
            return b;
        }

        static VRCExpressionsMenu.Control Radial(string name, string parameter) => new VRCExpressionsMenu.Control
        {
            name = name,
            type = VRCExpressionsMenu.Control.ControlType.RadialPuppet,
            subParameters = new[] { new VRCExpressionsMenu.Control.Parameter { name = parameter } },
        };

        static VRCExpressionsMenu.Control SubMenu(string name, VRCExpressionsMenu menu) => new VRCExpressionsMenu.Control
        {
            name = name,
            type = VRCExpressionsMenu.Control.ControlType.SubMenu,
            subMenu = menu,
        };

        /// <summary>
        /// The motions' sub menu on the expressions menu's top level: the motions (each a toggle of the slot) and the Height dial;
        /// the motions get a sub menu of their own when it would be
        /// more than 8 controls.
        /// </summary>
        static IEnumerable<string> AddMenu(BuildContext ctx, BaviMotionPatcher input, List<BaviMotionPatcher.MotionSlot> motions)
        {
            var descriptor = ctx.AvatarRootObject.GetComponent<VRCAvatarDescriptor>();
            if (descriptor == null)
            {
                yield break;
            }
            bool placement = motions.Any(p => p.body != null);
            bool height = placement && input.heightDial;

            VRCExpressionParameters parameters = descriptor.expressionParameters != null
                ? Object.Instantiate(descriptor.expressionParameters)
                : ScriptableObject.CreateInstance<VRCExpressionParameters>();
            List<VRCExpressionParameters.Parameter> list = (parameters.parameters ?? new VRCExpressionParameters.Parameter[0]).ToList();
            void Synced(string name, VRCExpressionParameters.ValueType type, float value)
            {
                if (list.All(p => p.name != name))
                {
                    list.Add(new VRCExpressionParameters.Parameter { name = name, valueType = type, defaultValue = value, saved = false, networkSynced = true });
                }
            }
            Synced(BaviMotionParameters.Slot, VRCExpressionParameters.ValueType.Int, 0f);
            if (height) Synced(BaviMotionParameters.Height, VRCExpressionParameters.ValueType.Float, 0.5f);
            parameters.parameters = list.ToArray();
            if (parameters.CalcTotalCost() > VRCExpressionParameters.MAX_PARAMETER_COST)
            {
                yield return $"no room for the motions' parameters ({parameters.CalcTotalCost()}/{VRCExpressionParameters.MAX_PARAMETER_COST} bits): no menu";
                Object.DestroyImmediate(parameters);
                yield break;
            }

            VRCExpressionsMenu menu = descriptor.expressionsMenu != null
                ? Object.Instantiate(descriptor.expressionsMenu)
                : ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            menu.controls ??= new List<VRCExpressionsMenu.Control>();
            if (menu.controls.Count >= VRCExpressionsMenu.MAX_CONTROLS)
            {
                yield return $"the expressions menu's top level is full ({VRCExpressionsMenu.MAX_CONTROLS}): no menu (the parameter {BaviMotionParameters.Slot} is there, e.g. for Modular Avatar menu items)";
                Object.DestroyImmediate(menu);
            }
            else
            {
                var toggles = motions.Select((p, i) => new VRCExpressionsMenu.Control
                {
                    name = string.IsNullOrWhiteSpace(p.name) ? $"Motion {i + 1}" : p.name,
                    type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = BaviMotionParameters.Slot },
                    value = i + 1,
                }).ToList();
                var placementControls = new List<VRCExpressionsMenu.Control>();
                if (height) placementControls.Add(Radial("Height", BaviMotionParameters.Height));
                var sub = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                sub.name = "Bavi Motion";
                sub.controls = new List<VRCExpressionsMenu.Control>();
                if (toggles.Count + placementControls.Count <= VRCExpressionsMenu.MAX_CONTROLS)
                {
                    sub.controls.AddRange(toggles);
                }
                else
                {
                    var more = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                    more.name = "Bavi Motions";
                    more.controls = toggles;
                    ctx.AssetSaver.SaveAsset(more);
                    sub.controls.Add(SubMenu("Motions", more));
                }
                sub.controls.AddRange(placementControls);
                ctx.AssetSaver.SaveAsset(sub);
                menu.controls.Add(SubMenu(string.IsNullOrWhiteSpace(input.menuName) ? "Motions" : input.menuName, sub));
                ctx.AssetSaver.SaveAsset(menu);
                descriptor.expressionsMenu = menu;
            }
            ctx.AssetSaver.SaveAsset(parameters);
            descriptor.expressionParameters = parameters;
            descriptor.customExpressions = true;
        }
    }
}
