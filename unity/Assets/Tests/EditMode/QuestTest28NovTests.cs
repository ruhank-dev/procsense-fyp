using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProcSense.Core;
using ProcSense.Core.Actions;
using ProcSense.Core.Content;
using ProcSense.Core.Workflow;
using ProcSense.VR.Bridge;
using ProcSense.VR.Interaction;
using ProcSense.VR.UI.Kit;
using ProcSense.VR.UI.Training;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    /// <summary>The fixes of the Quest test of 28 Nov 2026: the frame rate in a long case, the trigger on the patient, moving menus with the grip.</summary>
    public class QuestTest28NovTests
    {
        private static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        [SetUp] public void Fresh() => CheckCache.Clear();

        private static Session NewSession()
        {
            var content = ContentLoader.Load(new FileContentReader(Path.Combine(Repo, "content")), new[] { "VAR-S1-A" }, new[] { "VAR-S1-A" });
            return new Session(content.Cases["VAR-S1-A"], 42, SessionMode.Practice, Subsystems.Default(content))
            { Checker = new Session.CheckSource(content, () => Subsystems.Default(content)) };
        }

        private static SimAction Act(string verb) => new SimAction(verb, "patient", Channel.Vr, new Dictionary<string, string>());

        [Test]
        public void The_guidance_asks_the_engine_once_per_change_not_once_per_frame()
        {
            var s = NewSession();
            for (int frame = 0; frame < 300; frame++) CheckCache.Check(s, Act("introduce_self"), frame / 72f);   // four seconds at 72 fps
            Assert.AreEqual(1, CheckCache.EngineCalls, "an accepted step is asked once while nothing happens");
            s.Apply(Act("introduce_self"));
            CheckCache.Check(s, Act("introduce_self"), 5f);
            Assert.AreEqual(2, CheckCache.EngineCalls, "a new log entry asks again");
        }

        [Test]
        public void A_refused_step_is_asked_again_after_a_while_because_it_may_only_wait_for_the_clock()
        {
            var s = NewSession();
            var first = CheckCache.Check(s, Act("not_a_registered_verb"), 0f);
            Assert.IsFalse(first.Accepted);
            for (float t = 0; t < CheckCache.RetryRefusedAfter - .1f; t += 1 / 72f) CheckCache.Check(s, Act("not_a_registered_verb"), t);
            Assert.AreEqual(1, CheckCache.EngineCalls, "not every frame");
            CheckCache.Check(s, Act("not_a_registered_verb"), CheckCache.RetryRefusedAfter + .1f);
            Assert.AreEqual(2, CheckCache.EngineCalls, "asked again once the clock may have changed it");
            Assert.AreEqual(s.Check(Act("not_a_registered_verb")).Reason, first.Reason, "the cached answer is the engine's");
        }

        [Test]
        public void Only_a_menu_control_on_the_way_stops_the_trigger_selecting_the_patient()
        {
            var canvas = new GameObject("menu", typeof(RectTransform), typeof(Canvas));
            try
            {
                var label = new GameObject("label", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                label.transform.SetParent(canvas.transform, false);
                var button = new GameObject("button", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
                button.transform.SetParent(canvas.transform, false);
                var text = new GameObject("text", typeof(RectTransform));
                text.transform.SetParent(button.transform, false);
                Assert.IsFalse(InteractableSelector.OnControl(label), "a panel background or a line of text");
                Assert.IsTrue(InteractableSelector.OnControl(button));
                Assert.IsTrue(InteractableSelector.OnControl(text), "the label inside a button");
                Assert.IsFalse(InteractableSelector.OnControl(null));
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void The_guidance_line_takes_no_rays()
        {
            var go = new GameObject("line", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.GraphicRaycaster));
            try
            {
                var img = new GameObject("panel", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                img.transform.SetParent(go.transform, false);
                GuidanceArrow.NoRays(go.GetComponent<Canvas>());
                Assert.IsNull(go.GetComponent<UnityEngine.EventSystems.BaseRaycaster>());
                Assert.IsFalse(img.GetComponent<UnityEngine.UI.Image>().raycastTarget);
                Assert.IsFalse(go.GetComponent<CanvasGroup>().blocksRaycasts);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void A_menu_held_with_the_grip_rides_on_the_ray_and_faces_the_eyes()
        {
            var menu = new GameObject("menu");
            var head = new GameObject("head");
            var hand = new GameObject("hand");
            try
            {
                menu.transform.position = new Vector3(0, 1.4f, 1f);
                head.transform.position = new Vector3(0, 1.6f, 0);
                hand.transform.position = new Vector3(.2f, 1.2f, .3f);
                var grab = menu.AddComponent<PanelGrab>();
                var ray = new Ray(hand.transform.position, (menu.transform.position - hand.transform.position).normalized);
                float d = Vector3.Distance(hand.transform.position, menu.transform.position);
                grab.Grab(hand.transform, ray, d);
                Assert.IsTrue(grab.Held);
                var turned = new Ray(hand.transform.position, Quaternion.Euler(0, 40, 0) * ray.direction);
                grab.Follow(turned, head.transform);
                Assert.AreEqual(d, Vector3.Distance(hand.transform.position, menu.transform.position), .01f, "the same distance on the ray");
                var toMenu = (menu.transform.position - head.transform.position).normalized;
                Assert.Greater(Vector3.Dot(menu.transform.forward, toMenu), .99f, "turned to the eyes");
                Assert.AreEqual(0f, Vector3.Angle(Vector3.ProjectOnPlane(menu.transform.up, menu.transform.forward), Vector3.ProjectOnPlane(Vector3.up, menu.transform.forward)), .5f, "upright");
                Assert.IsTrue(grab.MovedByHand);
                grab.Drop();
                Assert.IsFalse(grab.Held);
            }
            finally { Object.DestroyImmediate(menu); Object.DestroyImmediate(head); Object.DestroyImmediate(hand); }
        }

        [Test]
        public void A_form_field_opens_the_controller_keyboard_and_the_keys_type_into_it()
        {
            var form = ProcSense.VR.UI.Kit.Kit.Canvas("form", null, new Vector2(600, 400), .8f);
            try
            {
                var field = ProcSense.VR.Views.UiKit.Input(form.transform, new Vector2(10, 10), new Vector2(300, 40));
                string seen = "";
                field.onValueChanged.AddListener(v => seen = v);
                var kb = ProcSense.VR.Views.WorldKeyboard.Open(field);
                Assert.IsTrue(kb.Shown);
                kb.Letter("1"); kb.Letter("5");
                Assert.AreEqual("15", field.text);
                Assert.AreEqual("15", seen, "the form hears the value");
                kb.Backspace(); kb.Insert("0");
                Assert.AreEqual("10", field.text);
                kb.Clear(); kb.Letter("k"); kb.Insert("="); kb.Insert("6"); kb.Insert("."); kb.Insert("6");
                Assert.AreEqual("k=6.6", field.text, "the marks a read-back needs");
                kb.Hide();
                Assert.IsFalse(kb.Shown);
            }
            finally
            {
                if (ProcSense.VR.Views.WorldKeyboard.Current != null) Object.DestroyImmediate(ProcSense.VR.Views.WorldKeyboard.Current.gameObject);
                Object.DestroyImmediate(form.gameObject);
            }
        }
    }
}
