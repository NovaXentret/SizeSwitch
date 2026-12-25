using System;
using System.IO;
using System.Linq;
using com.vrcfury.api;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDK3.Dynamics.Constraint.Components;

namespace SizeSwitch
{
    /// <summary>
    /// Adds synced smooth resizing to an avatar. SizeSwitch sends the size the wearer has right now as a synced
    /// parameter. On other people's screens a scale constraint holds the body at that size until VRChat's own size catches up.
    /// VRChat's late size also throws the hips up or down for a moment, because it places them using the old size until the
    /// change has finished easing in. So during a resize the hips stay at the same height relative to the body's size.
    /// Costs 9 synced bits. Does nothing on the wearer's own screen.
    /// </summary>
    public static class SizeSwitchSync
    {
        const string Live = "SizeSwitch/Live", Resizing = "SizeSwitch/Resizing";
        const string LiveSmooth = "SizeSwitch/LiveSmooth", Smoothing = "SizeSwitch/Smoothing";
        const string ObjectName = "SizeSwitch Smooth Sync", Body = "Body Size", Anchor = "Size Anchor", Follow = "Size Anchor/Hip Height", Hold = "Hold Hips";
        const string Title = "SizeSwitch smooth sync";
        // Live is log2(size / normal size) / Octaves. The app uses the same number, so both must change together.
        const float Octaves = 4;
        const int StepsPerOctave = 4;

        [MenuItem("Tools/SizeSwitch/Add smooth sync to avatar")]
        static void Add()
        {
            var avatar = Find();
            if (avatar == null) return;
            var animator = avatar.GetComponent<Animator>();
            var hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (hips == null) { Say("This avatar has no humanoid Hips bone, so smooth sync can't be added to it."); return; }

            var old = avatar.transform.Find(ObjectName);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            var name = string.Concat(avatar.gameObject.name.Select(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_')).Trim();
            if (name.Length == 0) name = "Avatar";
            var folder = "Assets/SizeSwitch/Smooth Sync/" + name;
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();

            // The size of the hips in the world when the avatar is at its normal size.
            var above = avatar.transform.parent == null ? Vector3.one : avatar.transform.parent.lossyScale;
            var normal = new Vector3(hips.lossyScale.x / above.x, hips.lossyScale.y / above.y, hips.lossyScale.z / above.z);

            var root = new GameObject(ObjectName);
            root.transform.SetParent(avatar.transform, false);
            var body = new GameObject(Body);
            body.transform.SetParent(root.transform, false);
            var c = body.AddComponent<VRCScaleConstraint>();
            c.TargetTransform = hips;
            c.Sources.Add(new VRCConstraintSource(WorldSize(), 1));
            c.ScaleAtRest = hips.localScale;
            c.ScaleOffset = normal;
            c.GlobalWeight = 0;
            c.Locked = true;
            c.IsActive = true;

            // Always the size of the avatar in the synced value, so anything inside it grows and shrinks smoothly.
            var anchor = new GameObject("Size Anchor");
            anchor.transform.SetParent(root.transform, false);
            var whole = new Vector3(avatar.transform.lossyScale.x / above.x, avatar.transform.lossyScale.y / above.y, avatar.transform.lossyScale.z / above.z);
            var a = anchor.AddComponent<VRCScaleConstraint>();
            a.Sources.Add(new VRCConstraintSource(WorldSize(), 1));
            a.ScaleOffset = whole;
            a.Locked = true;
            a.IsActive = true;

            // Follows the hips between resizes. The smoothing means it remembers where they were just before one starts.
            var follow = new GameObject("Hip Height");
            follow.transform.SetParent(anchor.transform, false);
            follow.transform.position = hips.position;
            var f = follow.AddComponent<VRCPositionConstraint>();
            f.Sources.Add(new VRCConstraintSource(hips, 1));
            f.PositionAtRest = follow.transform.localPosition;
            f.SmoothingFactor = 0.4f;
            f.Locked = true;
            f.IsActive = true;

            // Puts the hips there during a resize. Off otherwise, because even at weight 0 a constraint would move them.
            var hold = new GameObject(Hold);
            hold.transform.SetParent(root.transform, false);
            var h = hold.AddComponent<VRCPositionConstraint>();
            h.TargetTransform = hips;
            h.Sources.Add(new VRCConstraintSource(follow.transform, 1));
            h.PositionAtRest = hips.localPosition;
            // Only the height, so walking still shows. The hips' parent can be turned, so find which way is up for it.
            var up = hips.parent.InverseTransformDirection(avatar.transform.up);
            float ux = Mathf.Abs(up.x), uy = Mathf.Abs(up.y), uz = Mathf.Abs(up.z), most = Mathf.Max(ux, uy, uz);
            if (most > 0.99f) { h.AffectsPositionX = ux == most; h.AffectsPositionY = uy == most; h.AffectsPositionZ = uz == most; }
            h.Locked = true;
            h.IsActive = false;

            var fury = FuryComponents.CreateFullController(root);
            fury.AddController(Controller(folder + "/Smooth Sync.controller", normal, whole));
            fury.AddParams(Params(folder + "/Smooth Sync Parameters.asset"));
            fury.AddGlobalParam("SizeSwitch/*");

            AssetDatabase.SaveAssets();
            Undo.RegisterCreatedObjectUndo(root, "Add SizeSwitch smooth sync");
            EditorUtility.SetDirty(avatar.gameObject);
            Selection.activeGameObject = root;
            Say("Added to " + avatar.gameObject.name + ". Upload the avatar as usual.\n\nIt uses 9 synced bits. To take it off, delete \"" + ObjectName + "\" from the avatar.");
        }

        static VRCAvatarDescriptor Find()
        {
            var picked = Selection.activeGameObject == null ? null : Selection.activeGameObject.GetComponentInParent<VRCAvatarDescriptor>();
            if (picked != null && !EditorUtility.IsPersistent(picked)) return picked;
            var all = UnityEngine.Object.FindObjectsOfType<VRCAvatarDescriptor>();
            if (all.Length == 1) return all[0];
            Say(all.Length == 0 ? "Open the scene with your avatar in it first." : "Click your avatar in the Hierarchy first, then choose this again.");
            return null;
        }
        static void Say(string text) { EditorUtility.DisplayDialog(Title, text, "OK"); }

        // An empty prefab that isn't part of the avatar, so its size is always exactly 1.
        static Transform WorldSize()
        {
            const string path = "Assets/SizeSwitch/Smooth Sync/World Size.prefab";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null)
            {
                var temp = new GameObject("World Size");
                asset = PrefabUtility.SaveAsPrefabAsset(temp, path);
                UnityEngine.Object.DestroyImmediate(temp);
            }
            return asset.transform;
        }

        static VRCExpressionParameters Params(string path)
        {
            AssetDatabase.DeleteAsset(path);
            var p = ScriptableObject.CreateInstance<VRCExpressionParameters>();
            p.parameters = new[]
            {
                new VRCExpressionParameters.Parameter { name = Live, valueType = VRCExpressionParameters.ValueType.Float, defaultValue = 0, saved = false, networkSynced = true },
                new VRCExpressionParameters.Parameter { name = Resizing, valueType = VRCExpressionParameters.ValueType.Bool, defaultValue = 0, saved = false, networkSynced = true }
            };
            AssetDatabase.CreateAsset(p, path);
            return p;
        }

        static AnimatorController Controller(string path, Vector3 normal, Vector3 whole)
        {
            AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            ac.AddParameter(Live, AnimatorControllerParameterType.Float);
            ac.AddParameter(LiveSmooth, AnimatorControllerParameterType.Float);
            ac.AddParameter(Smoothing, AnimatorControllerParameterType.Float);
            var ps = ac.parameters; ps.First(p => p.name == Smoothing).defaultFloat = 0.85f; ac.parameters = ps;
            ac.AddParameter(Resizing, AnimatorControllerParameterType.Bool);
            ac.AddParameter("IsLocal", AnimatorControllerParameterType.Bool);

            // Each frame: LiveSmooth = 0.15 * Live + 0.85 * LiveSmooth. This evens out the steps the network sends.
            var low = Clip(ac, "Live -1", c => Set(c, "", typeof(Animator), LiveSmooth, -1));
            var high = Clip(ac, "Live 1", c => Set(c, "", typeof(Animator), LiveSmooth, 1));
            var keep = Tree(ac, "Smooth", Smoothing);
            keep.AddChild(Between(ac, "New", Live, low, high), 0);
            keep.AddChild(Between(ac, "Old", LiveSmooth, low, high), 1);
            Layer(ac, "SizeSwitch Smooth", ac.layers.Length == 1).AddState("Smooth").motion = keep;

            // Turns LiveSmooth back into a real size.
            var size = Tree(ac, "Size", LiveSmooth);
            var steps = (int)(Octaves * StepsPerOctave);
            for (var i = -steps; i <= steps; i++)
            {
                var times = Mathf.Pow(2, (float)i / StepsPerOctave);
                size.AddChild(Clip(ac, "Size " + i, c =>
                {
                    Set(c, Body, typeof(VRCScaleConstraint), "ScaleOffset.x", normal.x * times);
                    Set(c, Body, typeof(VRCScaleConstraint), "ScaleOffset.y", normal.y * times);
                    Set(c, Body, typeof(VRCScaleConstraint), "ScaleOffset.z", normal.z * times);
                    Set(c, Anchor, typeof(VRCScaleConstraint), "ScaleOffset.x", whole.x * times);
                    Set(c, Anchor, typeof(VRCScaleConstraint), "ScaleOffset.y", whole.y * times);
                    Set(c, Anchor, typeof(VRCScaleConstraint), "ScaleOffset.z", whole.z * times);
                }), (float)i / steps);
            }
            Layer(ac, "SizeSwitch Size", false).AddState("Size").motion = size;

            // Only takes over for other people, and only during a resize.
            TakeOver(ac, "SizeSwitch Take Over", 0.1f, 0.4f, (c, on) => Set(c, Body, typeof(VRCScaleConstraint), "GlobalWeight", on ? 1 : 0));
            // These two swap at once. They are on/off switches, so a fade would leave both on.
            TakeOver(ac, "SizeSwitch Hold Hips", 0, 0, (c, on) =>
            {
                Set(c, Follow, typeof(VRCPositionConstraint), "IsActive", on ? 0 : 1);
                Set(c, Hold, typeof(VRCPositionConstraint), "IsActive", on ? 1 : 0);
            });

            EditorUtility.SetDirty(ac);
            return ac;
        }

        static void TakeOver(AnimatorController ac, string name, float fadeIn, float fadeOut, Action<AnimationClip, bool> fill)
        {
            var sm = Layer(ac, name, false);
            var off = sm.AddState("Off"); off.motion = Clip(ac, name + " Off", c => fill(c, false));
            var on = sm.AddState("On"); on.motion = Clip(ac, name + " On", c => fill(c, true));
            sm.defaultState = off;
            var start = off.AddTransition(on); start.hasExitTime = false; start.hasFixedDuration = true; start.duration = fadeIn;
            start.AddCondition(AnimatorConditionMode.If, 0, Resizing); start.AddCondition(AnimatorConditionMode.IfNot, 0, "IsLocal");
            var stop = on.AddTransition(off); stop.hasExitTime = false; stop.hasFixedDuration = true; stop.duration = fadeOut;
            stop.AddCondition(AnimatorConditionMode.IfNot, 0, Resizing);
        }
        static AnimatorStateMachine Layer(AnimatorController ac, string name, bool first)
        {
            if (!first) ac.AddLayer(name);
            var layers = ac.layers;
            var l = layers[layers.Length - 1];
            l.name = name; l.defaultWeight = 1;
            ac.layers = layers;
            return l.stateMachine;
        }
        static BlendTree Tree(AnimatorController ac, string name, string param)
        {
            var t = new BlendTree { name = name, blendType = BlendTreeType.Simple1D, blendParameter = param, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(t, ac);
            return t;
        }
        static BlendTree Between(AnimatorController ac, string name, string param, Motion low, Motion high)
        {
            var t = Tree(ac, name, param);
            t.AddChild(low, -1); t.AddChild(high, 1);
            return t;
        }
        static AnimationClip Clip(AnimatorController ac, string name, Action<AnimationClip> fill)
        {
            var c = new AnimationClip { name = name, hideFlags = HideFlags.HideInHierarchy };
            fill(c);
            AssetDatabase.AddObjectToAsset(c, ac);
            return c;
        }
        static void Set(AnimationClip c, string path, Type type, string property, float value)
        {
            AnimationUtility.SetEditorCurve(c, EditorCurveBinding.FloatCurve(path, type, property), AnimationCurve.Constant(0, 1 / 60f, value));
        }
    }
}
