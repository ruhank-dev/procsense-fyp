using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace ProcSense.EditorTools.QA
{
    /// <summary>
    /// Scenario QA (Quest test of 30 Nov 2026: "when I press a button in the patient's window nothing happens"): drives the XR Device Simulator's right controller like a hand: aim it at a
    /// point in the world and hold or release the trigger, so a test presses the real button through the controller ray and the UI input module, not the action behind it. Call it from
    /// Play mode on separate frames (aim, then trigger down, then up).
    /// </summary>
    public static class XrPoke
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const int TriggerButton = 5, GripButton = 4;

        private static UnityEngine.Object Simulator()
        {
            var type = Type.GetType("UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRDeviceSimulator, Unity.XR.Interaction.Toolkit");
            return type == null ? null : UnityEngine.Object.FindAnyObjectByType(type);
        }

        /// <summary>Puts the right controller beside the eyes and points it at <paramref name="world"/>; the trigger held or not.</summary>
        public static string Aim(Vector3 world, bool trigger)
        {
            var sim = Simulator();
            if (sim == null) return "no XR Device Simulator";
            var offset = GameObject.Find("Camera Offset");
            var cam = Camera.main;
            if (offset == null || cam == null) return "no rig";
            var space = offset.transform;
            var eyeLocal = space.InverseTransformPoint(cam.transform.position);
            var handLocal = eyeLocal + new Vector3(.12f, -.15f, .15f);
            var dirLocal = space.InverseTransformDirection((world - space.TransformPoint(handLocal)).normalized);
            var rot = Quaternion.LookRotation(dirLocal, Vector3.up);
            var field = sim.GetType().GetField("m_RightControllerState", Any);
            object state = field.GetValue(sim);
            var st = state.GetType();
            st.GetField("devicePosition").SetValue(state, handLocal);
            st.GetField("deviceRotation").SetValue(state, rot);
            st.GetField("trigger").SetValue(state, trigger ? 1f : 0f);
            var buttonsField = st.GetField("buttons");
            ushort buttons = (ushort)buttonsField.GetValue(state);
            buttons = trigger ? (ushort)(buttons | (1 << TriggerButton)) : (ushort)(buttons & ~(1 << TriggerButton));
            buttonsField.SetValue(state, buttons);
            var tracked = st.GetField("isTracked"); if (tracked != null) tracked.SetValue(state, true);
            var tracking = st.GetField("trackingState"); if (tracking != null) tracking.SetValue(state, 3);
            field.SetValue(sim, state);
            var euler = sim.GetType().GetField("m_RightControllerEuler", Any); if (euler != null) euler.SetValue(sim, rot.eulerAngles);
            return "aimed" + (trigger ? " with the trigger held" : "");
        }

        /// <summary>The result of the last <see cref="Click"/>: "" while it runs, then what the ray was on when the trigger went down.</summary>
        public static string LastClick { get; private set; } = "";

        /// <summary>
        /// A click as a hand makes it, over several frames: aim at the element, wait until the right hand's ray is on it (up to 30 frames), hold the trigger for 3 frames, release.
        /// Poll <see cref="LastClick"/>.
        /// </summary>
        public static void Click(RectTransform element)
        {
            LastClick = "";
            int frame = 0, held = -1;
            var target = Centre(element);
            Aim(target, false);
            void Step()
            {
                frame++;
                if (element == null) { LastClick = "the element is gone"; Done(); return; }
                if (held < 0)
                {
                    Aim(target, false);
                    if (RayHit().Contains(element.name) || RayHit().Contains(element.GetComponentInChildren<TMPro.TMP_Text>(true)?.transform.name ?? "\u0000")) { held = 0; Aim(target, true); }
                    else if (frame > 30) { LastClick = "the ray never reached " + element.name + " (" + RayHit() + ")"; Done(); }
                    return;
                }
                if (++held < 3) { Aim(target, true); return; }
                Aim(target, false);
                LastClick = "clicked " + element.name;
                Done();
            }
            void Done() => UnityEditor.EditorApplication.update -= Step;
            UnityEditor.EditorApplication.update += Step;
        }

        /// <summary>The report of the last <see cref="OpenEveryWindow"/>: "" while it runs.</summary>
        public static string WindowsReport { get; private set; } = "";

        /// <summary>
        /// Quest test 30 Nov 2026 ("I click on the doctor and nothing pops up"): for every person and thing a trainee can point at, stand 1.2 m in front of it facing it, point the right
        /// controller at it, pull the trigger and see whether its window opened. Runs over frames; poll <see cref="WindowsReport"/>.
        /// </summary>
        public static void OpenEveryWindow()
        {
            WindowsReport = "";
            var targets = ProcSense.VR.Interaction.Interactable.All.Where(i => i != null && i.isActiveAndEnabled && ProcSense.VR.Interaction.InteractableSelector.Bounds(i, out _))
                                   .GroupBy(i => i.EntityType + "|" + i.name).Select(g => g.First()).ToList();
            var lines = new System.Collections.Generic.List<string>();
            int index = 0, frame = 0, side = 0, opened = 0;
            Vector3 aim = Vector3.zero;
            void Step()
            {
                if (index >= targets.Count) { WindowsReport = string.Join("\n", lines) + "\nDONE"; UnityEditor.EditorApplication.update -= Step; if (ProcSense.VR.Interaction.ContextPanel.Open != null) ProcSense.VR.Interaction.ContextPanel.Open.Close(); return; }
                var t = targets[index];
                frame++;
                if (frame == 1)
                {
                    if (ProcSense.VR.Interaction.ContextPanel.Open != null) ProcSense.VR.Interaction.ContextPanel.Open.Close();
                    ProcSense.VR.Interaction.InteractableSelector.Bounds(t, out var b);
                    aim = AimPoint(t);
                    var rig = UnityEngine.Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>(); var cam = Camera.main.transform;
                    var to = Quaternion.Euler(0, 90 * side, 0) * Vector3.forward;   // from four sides
                    Stand(new Vector3(aim.x, 0, aim.z) - to * (1.0f + Mathf.Max(b.extents.x, b.extents.z)), to);
                    Aim(aim, false);
                    return;
                }
                if (frame < 8) { Aim(aim, false); return; }                    // the ray settles on it
                if (frame < 11) { Aim(aim, true); return; }                    // trigger down
                if (frame < 14) { Aim(aim, false); return; }                   // released
                var open = ProcSense.VR.Interaction.ContextPanel.Open;
                if (open != null && open.Entity == t) opened++;
                else
                {
                    var sel = UnityEngine.Object.FindAnyObjectByType<ProcSense.VR.Interaction.InteractableSelector>();
                    var hand = UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor>(FindObjectsSortMode.None).FirstOrDefault(x => x.handedness == UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Right);
                    var picked = hand != null ? ProcSense.VR.Interaction.InteractableSelector.Pick(new Ray(hand.transform.position, hand.transform.forward), ProcSense.VR.Interaction.Interactable.All, out float at) : null;
                    float at2 = 0; if (hand != null) ProcSense.VR.Interaction.InteractableSelector.Pick(new Ray(hand.transform.position, hand.transform.forward), ProcSense.VR.Interaction.Interactable.All, out at2);
                    lines.Add("     side " + side + ": window " + (open != null ? open.Entity.name : "none") + ", picks " + (picked != null ? picked.name + " at " + at2.ToString("F2") : "none") + ", busy " + (hand != null && ProcSense.VR.Interaction.InteractableSelector.Busy(hand.transform, at2)) + ", " + RayHit());
                }
                frame = 0;
                if (++side < 4) return;
                lines.Add((opened > 0 ? "OPENS   " : "NOTHING ") + t.EntityType + " (" + t.name + ", " + t.gameObject.scene.name + ") from " + opened + " of 4 sides");
                index++; side = 0; opened = 0;
            }
            UnityEditor.EditorApplication.update += Step;
        }

        /// <summary>
        /// Puts the simulated player standing at <paramref name="spot"/> (eyes at 1.36 m, a standing adult), facing <paramref name="facing"/>. The body's collision capsule is switched off while
        /// it is moved (moving it under its feet made it sink through the floor between placements: rays ended up starting 6 cm above the ground).
        /// </summary>
        public static void Stand(Vector3 spot, Vector3 facing)
        {
            var rig = UnityEngine.Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            var cam = Camera.main.transform;
            var cc = rig.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            facing = Vector3.ProjectOnPlane(facing, Vector3.up); if (facing.sqrMagnitude < 1e-4f) facing = Vector3.forward;
            rig.transform.rotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
            var off = cam.position - rig.transform.position;
            rig.transform.position = new Vector3(spot.x - off.x, 1.36f - off.y, spot.z - off.z);
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
        }

        /// <summary>Where a person aims at something: the middle of its biggest part (an entity made of several parts can have empty space in the middle of its overall box).</summary>
        public static Vector3 AimPoint(ProcSense.VR.Interaction.Interactable i)
        {
            var boxes = i.Hitboxes;
            if (boxes.Count == 0) { ProcSense.VR.Interaction.InteractableSelector.Bounds(i, out var b); return b.center; }
            var big = boxes.OrderByDescending(b => b.size.x * b.size.y * b.size.z).First();
            return i.transform.TransformPoint(big.center);
        }

        /// <summary>The centre of a UI element in the world.</summary>
        public static Vector3 Centre(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return (corners[0] + corners[2]) / 2f;
        }

        /// <summary>What the right hand's ray is on now: the UI object and its distance, or "nothing".</summary>
        /// <summary>The UI object the right hand's ray is on now, or null.</summary>
        public static GameObject RayHitObject()
        {
            foreach (var i in UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor>(FindObjectsSortMode.None))
            {
                if (i.handedness != UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Right) continue;
                if (i is UnityEngine.XR.Interaction.Toolkit.UI.IUIInteractor ui && ui.TryGetUIModel(out var m)) return m.currentRaycast.gameObject;
            }
            return null;
        }

        public static string RayHit()
        {
            foreach (var i in UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor>(FindObjectsSortMode.None))
            {
                if (i.handedness != UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Right) continue;
                if (i is UnityEngine.XR.Interaction.Toolkit.UI.IUIInteractor ui && ui.TryGetUIModel(out var m))
                    return i.GetType().Name + " ui: " + (m.currentRaycast.gameObject != null ? m.currentRaycast.gameObject.name + " at " + m.currentRaycast.distance.ToString("F2") : "nothing")
                           + " | ray from " + i.transform.position.ToString("F2") + " dir " + i.transform.forward.ToString("F2");
            }
            return "no right-hand ray";
        }
    }
}
