using System;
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

        /// <summary>The centre of a UI element in the world.</summary>
        public static Vector3 Centre(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return (corners[0] + corners[2]) / 2f;
        }

        /// <summary>What the right hand's ray is on now: the UI object and its distance, or "nothing".</summary>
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
