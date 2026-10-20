#nullable enable

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Bavi.MotionPatcher.Editor
{
    /// <summary>
    /// Makes an FX controller's gesture logic follow recorded gestures (Bavi Motion Patcher), on NDMF's virtual copy
    /// of the controller:
    /// <list type="bullet">
    /// <item>one layer (a direct blend tree, <see cref="InputLayer"/>) outputs Bavi/Motion/GestureLeftMix etc. (floats): the
    /// real GestureLeft, or Bavi/Motion/GestureLeft while Bavi/Motion/Playing is on, and the weights the same way;</item>
    /// <item>every condition, blend tree and state parameter in the other layers that reads a gesture or its weight
    /// reads the mix instead. Integer tests become float ranges (== k: k-0.5..k+0.5; != k: two transitions, below and
    /// above), so with nothing playing everything selects exactly what it did before.</item>
    /// </list>
    /// Only FX: values an animation writes to parameters don't reach VRChat's other playable layers (hand poses come from
    /// the motion's own finger muscles anyway).
    /// </summary>
    public static class BaviGesturePatcher
    {
        public sealed class Report
        {
            public int conditions, transitionsAdded, blendTrees, stateParameters;
            public readonly List<string> layers = new List<string>();
            public readonly HashSet<string> used = new HashSet<string>();
            public bool Patched => used.Count > 0;

            public override string ToString() => Patched
                ? $"patched {conditions} gesture conditions ({transitionsAdded} transitions added for !=), {blendTrees} blend trees, {stateParameters} motion-time/speed parameters in {layers.Count} FX layers ({string.Join(", ", layers)})"
                : "no gesture logic found in FX";
        }

        internal sealed class Hand
        {
            public string side = "", real = "", realWeight = "", recorded = "", recordedWeight = "", mux = "", muxWeight = "";
        }

        internal static readonly Hand[] Hands =
        {
            new Hand
            {
                side = "Left", real = "GestureLeft", realWeight = "GestureLeftWeight",
                recorded = BaviMotionParameters.GestureLeft, recordedWeight = BaviMotionParameters.GestureLeftWeight,
                mux = BaviMotionParameters.GestureLeftMix, muxWeight = BaviMotionParameters.GestureLeftWeightMix,
            },
            new Hand
            {
                side = "Right", real = "GestureRight", realWeight = "GestureRightWeight",
                recorded = BaviMotionParameters.GestureRight, recordedWeight = BaviMotionParameters.GestureRightWeight,
                mux = BaviMotionParameters.GestureRightMix, muxWeight = BaviMotionParameters.GestureRightWeightMix,
            },
        };

        const int MaxGesture = 7;

        struct Target
        {
            public string mux;
            public bool integer;
        }

        sealed class Walk
        {
            public readonly Dictionary<string, Target> map = new Dictionary<string, Target>();
            public readonly HashSet<VirtualStateMachine> machines = new HashSet<VirtualStateMachine>();
            public readonly HashSet<VirtualMotion> motions = new HashSet<VirtualMotion>();
            public Report report = new Report();
            public int Uses => report.conditions + report.blendTrees + report.stateParameters;
        }

        static bool IsFloat(VirtualAnimatorController fx, string name) =>
            fx.Parameters.TryGetValue(name, out AnimatorControllerParameter? p) && p != null && p.type == AnimatorControllerParameterType.Float;

        /// <summary>Patches the FX controller; adds nothing when nothing in it reads a gesture.</summary>
        public static Report Patch(VirtualAnimatorController fx)
        {
            var walk = new Walk();
            foreach (Hand hand in Hands)
            {
                walk.map[hand.real] = new Target { mux = hand.mux, integer = !IsFloat(fx, hand.real) };
                walk.map[hand.realWeight] = new Target { mux = hand.muxWeight, integer = false };
            }
            foreach (VirtualLayer layer in fx.Layers.ToList())
            {
                int before = walk.Uses;
                if (layer.StateMachine != null)
                {
                    PatchMachine(layer.StateMachine, walk);
                }
                foreach (VirtualMotion motion in layer.SyncedLayerMotionOverrides.Values)
                {
                    PatchMotion(motion, walk);
                }
                if (walk.Uses > before)
                {
                    walk.report.layers.Add(layer.Name);
                }
            }
            if (!walk.report.Patched)
            {
                return walk.report;
            }

            var hands = Hands.Where(h => walk.report.used.Contains(h.real) || walk.report.used.Contains(h.realWeight)).ToList();
            AddParameters(fx, hands);
            foreach (Hand hand in hands)
            {
                if (walk.report.used.Contains(hand.real))
                {
                    // Nothing but the mix reads the real gesture any more, so it can be a float here (VRChat converts a
                    // built-in to the type the controller declares) and weight a blend tree instead of 9 states.
                    fx.SetParameter(hand.real, new AnimatorControllerParameter { name = hand.real, type = AnimatorControllerParameterType.Float });
                    AddMix(fx, hand.real, hand.recorded, hand.mux);
                }
                if (walk.report.used.Contains(hand.realWeight))
                {
                    AddMix(fx, hand.realWeight, hand.recordedWeight, hand.muxWeight);
                }
            }
            return walk.report;
        }

        // ---------------------------------------------------------------- rewriting the avatar's layers

        static void PatchMachine(VirtualStateMachine sm, Walk walk)
        {
            if (!walk.machines.Add(sm))
            {
                return;
            }
            sm.AnyStateTransitions = PatchTransitions(sm.AnyStateTransitions, walk);
            sm.EntryTransitions = PatchTransitions(sm.EntryTransitions, walk);
            if (sm.StateMachineTransitions.Count > 0)
            {
                ImmutableDictionary<VirtualStateMachine, ImmutableList<VirtualTransition>>.Builder machineTransitions = sm.StateMachineTransitions.ToBuilder();
                foreach (KeyValuePair<VirtualStateMachine, ImmutableList<VirtualTransition>> kv in sm.StateMachineTransitions)
                {
                    machineTransitions[kv.Key] = PatchTransitions(kv.Value, walk);
                }
                sm.StateMachineTransitions = machineTransitions.ToImmutable();
            }
            foreach (VirtualStateMachine.VirtualChildState child in sm.States)
            {
                VirtualState? state = child.State;
                if (state == null)
                {
                    continue;
                }
                state.Transitions = PatchTransitions(state.Transitions, walk);
                state.TimeParameter = Renamed(state.TimeParameter, walk);
                state.SpeedParameter = Renamed(state.SpeedParameter, walk);
                state.CycleOffsetParameter = Renamed(state.CycleOffsetParameter, walk);
                state.MirrorParameter = Renamed(state.MirrorParameter, walk);
                PatchMotion(state.Motion, walk);
            }
            foreach (VirtualStateMachine.VirtualChildStateMachine child in sm.StateMachines)
            {
                PatchMachine(child.StateMachine, walk);
            }
        }

        static string? Renamed(string? parameter, Walk walk)
        {
            if (parameter == null || !walk.map.TryGetValue(parameter, out Target target))
            {
                return parameter;
            }
            walk.report.stateParameters++;
            walk.report.used.Add(parameter);
            return target.mux;
        }

        static void PatchMotion(VirtualMotion? motion, Walk walk)
        {
            if (!(motion is VirtualBlendTree tree) || !walk.motions.Add(tree))
            {
                return;
            }
            bool changed = false;
            string Rename(string parameter)
            {
                if (string.IsNullOrEmpty(parameter) || !walk.map.TryGetValue(parameter, out Target target))
                {
                    return parameter;
                }
                changed = true;
                walk.report.used.Add(parameter);
                return target.mux;
            }
            tree.BlendParameter = Rename(tree.BlendParameter);
            if (tree.BlendType != BlendTreeType.Simple1D && tree.BlendType != BlendTreeType.Direct)
            {
                tree.BlendParameterY = Rename(tree.BlendParameterY);
            }
            if (tree.BlendType == BlendTreeType.Direct)
            {
                bool childChanged = false;
                foreach (VirtualBlendTree.VirtualChildMotion child in tree.Children)
                {
                    string renamed = Rename(child.DirectBlendParameter);
                    childChanged |= renamed != child.DirectBlendParameter;
                    child.DirectBlendParameter = renamed;
                }
                if (childChanged)
                {
                    tree.Children = tree.Children.ToImmutableList(); // marks the tree changed
                }
            }
            if (changed)
            {
                walk.report.blendTrees++;
            }
            foreach (VirtualBlendTree.VirtualChildMotion child in tree.Children)
            {
                PatchMotion(child.Motion, walk);
            }
        }

        static ImmutableList<T> PatchTransitions<T>(ImmutableList<T> transitions, Walk walk) where T : VirtualTransitionBase
        {
            ImmutableList<T>.Builder? result = null;
            for (int i = 0; i < transitions.Count; i++)
            {
                T transition = transitions[i];
                List<List<AnimatorCondition>>? alternatives = Rewrite(transition.Conditions, walk);
                if (alternatives == null)
                {
                    result?.Add(transition);
                    continue;
                }
                if (result == null)
                {
                    result = ImmutableList.CreateBuilder<T>();
                    result.AddRange(transitions.Take(i));
                }
                // Same place in the list (transition order is priority), one copy per alternative.
                for (int a = 0; a < alternatives.Count; a++)
                {
                    T copy = a == 0 ? transition : (T)transition.Clone();
                    copy.Conditions = alternatives[a].ToImmutableList();
                    result.Add(copy);
                }
                walk.report.transitionsAdded += alternatives.Count - 1;
            }
            return result?.ToImmutable() ?? transitions;
        }

        static AnimatorCondition Condition(string parameter, AnimatorConditionMode mode, float threshold) =>
            new AnimatorCondition { parameter = parameter, mode = mode, threshold = threshold };

        /// <summary>
        /// The conditions with every gesture test on the mix instead, as alternatives (any one of them true = the
        /// original true): more than one only for != tests. Null: nothing reads a gesture.
        /// </summary>
        static List<List<AnimatorCondition>>? Rewrite(ImmutableList<AnimatorCondition> conditions, Walk walk)
        {
            if (!conditions.Any(c => walk.map.ContainsKey(c.parameter)))
            {
                return null;
            }
            var alternatives = new List<List<AnimatorCondition>> { new List<AnimatorCondition>() };
            void AddToAll(AnimatorCondition c)
            {
                foreach (List<AnimatorCondition> alternative in alternatives)
                {
                    alternative.Add(c);
                }
            }
            foreach (AnimatorCondition c in conditions)
            {
                if (!walk.map.TryGetValue(c.parameter, out Target target))
                {
                    AddToAll(c);
                    continue;
                }
                walk.report.conditions++;
                walk.report.used.Add(c.parameter);
                if (!target.integer)
                {
                    // Floats only test greater / less: same threshold on the mix.
                    AddToAll(Condition(target.mux, c.mode, c.threshold));
                    continue;
                }
                float k = Mathf.Round(c.threshold);
                switch (c.mode)
                {
                    case AnimatorConditionMode.Equals:
                        AddToAll(Condition(target.mux, AnimatorConditionMode.Greater, k - 0.5f));
                        AddToAll(Condition(target.mux, AnimatorConditionMode.Less, k + 0.5f));
                        break;
                    case AnimatorConditionMode.NotEqual:
                        var split = new List<List<AnimatorCondition>>();
                        foreach (List<AnimatorCondition> alternative in alternatives)
                        {
                            // Gestures are 0..7: a side that can't happen needs no transition.
                            if (k > 0f)
                            {
                                split.Add(new List<AnimatorCondition>(alternative) { Condition(target.mux, AnimatorConditionMode.Less, k - 0.5f) });
                            }
                            if (k < MaxGesture)
                            {
                                split.Add(new List<AnimatorCondition>(alternative) { Condition(target.mux, AnimatorConditionMode.Greater, k + 0.5f) });
                            }
                        }
                        alternatives = split;
                        break;
                    case AnimatorConditionMode.Greater:
                        AddToAll(Condition(target.mux, AnimatorConditionMode.Greater, k + 0.5f));
                        break;
                    case AnimatorConditionMode.Less:
                        AddToAll(Condition(target.mux, AnimatorConditionMode.Less, k - 0.5f));
                        break;
                    case AnimatorConditionMode.If:
                        AddToAll(Condition(target.mux, AnimatorConditionMode.Greater, 0.5f));
                        break;
                    case AnimatorConditionMode.IfNot:
                        AddToAll(Condition(target.mux, AnimatorConditionMode.Less, 0.5f));
                        break;
                }
            }
            return alternatives;
        }

        // ---------------------------------------------------------------- the mix layers

        static void AddFloat(VirtualAnimatorController fx, string name)
        {
            if (!fx.Parameters.ContainsKey(name))
            {
                fx.SetParameter(name, new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
            }
        }

        static void AddParameters(VirtualAnimatorController fx, IEnumerable<Hand> hands)
        {
            AddFloat(fx, BaviMotionParameters.Playing);
            foreach (Hand hand in hands)
            {
                if (!fx.Parameters.ContainsKey(hand.real))
                {
                    fx.SetParameter(hand.real, new AnimatorControllerParameter { name = hand.real, type = AnimatorControllerParameterType.Int });
                }
                AddFloat(fx, hand.realWeight);
                AddFloat(fx, hand.recorded);
                AddFloat(fx, hand.recordedWeight);
                AddFloat(fx, hand.mux);
                AddFloat(fx, hand.muxWeight);
            }
        }

        /// <summary>A clip that holds an animator float at one value.</summary>
        internal static VirtualClip Hold(string parameter, float value)
        {
            VirtualClip clip = VirtualClip.Create($"Bavi {parameter} = {value:0.##}");
            clip.SetFloatCurve("", typeof(Animator), parameter, AnimationCurve.Constant(0f, 1f / 60f, value));
            return clip;
        }

        static VirtualBlendTree Blend1D(string name, string parameter, params (float threshold, VirtualMotion motion)[] children)
        {
            VirtualBlendTree tree = VirtualBlendTree.Create(name);
            tree.BlendType = BlendTreeType.Simple1D;
            tree.BlendParameter = parameter;
            tree.UseAutomaticThresholds = false;
            tree.Children = children.Select(c => new VirtualBlendTree.VirtualChildMotion { Motion = c.motion, Threshold = c.threshold }).ToImmutableList();
            return tree;
        }

        internal static VirtualStateTransition Immediate(VirtualState destination, params AnimatorCondition[] conditions)
        {
            VirtualStateTransition t = VirtualStateTransition.Create();
            t.SetDestination(destination);
            t.Conditions = conditions.ToImmutableList();
            t.ExitTime = null;
            t.Duration = 0f;
            t.HasFixedDuration = true;
            t.CanTransitionToSelf = false;
            return t;
        }

        /// <summary>The patch's one layer of its own (the mixes, and the motions' reset when there are any).</summary>
        public const string InputLayer = "Bavi Gesture Input";

        /// <summary>
        /// The direct blend tree (Write Defaults on) of <see cref="InputLayer"/>, made by whichever part needs it first:
        /// one always-running layer with no transitions to test, however many mixes it holds.
        /// </summary>
        internal static VirtualBlendTree InputTree(VirtualAnimatorController fx)
        {
            VirtualLayer? layer = fx.Layers.FirstOrDefault(l => l.Name == InputLayer);
            if (layer?.StateMachine?.DefaultState?.Motion is VirtualBlendTree existing)
            {
                return existing;
            }
            if (!fx.Parameters.ContainsKey(BaviMotionParameters.One))
            {
                fx.SetParameter(BaviMotionParameters.One, new AnimatorControllerParameter { name = BaviMotionParameters.One, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            }
            layer = fx.AddLayer(LayerPriority.Default, InputLayer);
            layer.DefaultWeight = 1f;
            VirtualBlendTree tree = VirtualBlendTree.Create(InputLayer);
            tree.BlendType = BlendTreeType.Direct;
            tree.NormalizedBlendValues = false;
            VirtualState state = layer.StateMachine!.AddState("Input", tree, new Vector3(300f, 0f, 0f));
            state.WriteDefaultValues = true;
            layer.StateMachine.DefaultState = state;
            return tree;
        }

        /// <summary>Adds a motion to the input tree, weighted by <paramref name="weight"/> (always 1 by default).</summary>
        internal static void AddInput(VirtualAnimatorController fx, VirtualMotion motion, string weight = BaviMotionParameters.One)
        {
            VirtualBlendTree tree = InputTree(fx);
            tree.Children = tree.Children.Add(new VirtualBlendTree.VirtualChildMotion { DirectBlendParameter = weight, Motion = motion });
        }

        /// <summary>
        /// mix = real × (1 - Playing) + recorded × Playing: each source weights (a direct tree's weights aren't clamped,
        /// so a gesture 0..7 works like a weight 0..1) a clip that writes 1 to the mix while it's the one that counts.
        /// </summary>
        static void AddMix(VirtualAnimatorController fx, string real, string recorded, string mix)
        {
            VirtualClip one = Hold(mix, 1f), zero = Hold(mix, 0f);
            AddInput(fx, Blend1D($"Bavi real {real}", BaviMotionParameters.Playing, (0f, one), (1f, zero)), real);
            AddInput(fx, Blend1D($"Bavi recorded {real}", BaviMotionParameters.Playing, (0f, zero), (1f, one)), recorded);
        }

        // ---------------------------------------------------------------- inspector summary (the source controller)

        /// <summary>How many places in a (source) controller read gestures, per layer: what the patch will change.</summary>
        public static List<(string layer, int uses)> Scan(AnimatorController? controller)
        {
            var result = new List<(string, int)>();
            if (controller == null)
            {
                return result;
            }
            HashSet<string> names = new HashSet<string>(Hands.SelectMany(h => new[] { h.real, h.realWeight }));
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                int uses = 0;
                var seen = new HashSet<Object>();
                void Conditions(AnimatorTransitionBase[] transitions)
                {
                    foreach (AnimatorTransitionBase t in transitions)
                    {
                        if (t != null) uses += t.conditions.Count(c => names.Contains(c.parameter));
                    }
                }
                void Motion(Motion? m)
                {
                    if (!(m is BlendTree tree) || !seen.Add(tree)) return;
                    if (names.Contains(tree.blendParameter) || names.Contains(tree.blendParameterY) || tree.children.Any(c => names.Contains(c.directBlendParameter))) uses++;
                    foreach (ChildMotion c in tree.children) Motion(c.motion);
                }
                void Machine(AnimatorStateMachine? sm)
                {
                    if (sm == null || !seen.Add(sm)) return;
                    Conditions(sm.anyStateTransitions);
                    Conditions(sm.entryTransitions);
                    foreach (ChildAnimatorStateMachine child in sm.stateMachines)
                    {
                        Conditions(sm.GetStateMachineTransitions(child.stateMachine));
                        Machine(child.stateMachine);
                    }
                    foreach (ChildAnimatorState child in sm.states)
                    {
                        AnimatorState s = child.state;
                        if (s == null) continue;
                        Conditions(s.transitions);
                        if (s.timeParameterActive && names.Contains(s.timeParameter)) uses++;
                        if (s.speedParameterActive && names.Contains(s.speedParameter)) uses++;
                        Motion(s.motion);
                    }
                }
                Machine(layer.stateMachine);
                if (uses > 0) result.Add((layer.name, uses));
            }
            return result;
        }
    }
}
