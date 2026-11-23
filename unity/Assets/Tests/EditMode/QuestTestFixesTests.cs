using NUnit.Framework;
using ProcSense.VR.Boot;
using ProcSense.VR.Bridge;
using ProcSense.VR.Flow;
using ProcSense.VR.Interaction;
using ProcSense.VR.UI.Theme;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    /// <summary>
    /// The fixes from the Quest test of 23 November 2026: no codes or rule ids shown to the trainee, panels hidden from behind instead of mirrored, a contextual panel that closes when the trainee
    /// walks away, a short scenario code instead of the 19-digit seed, and a doorway's static twin leaf hidden behind the working door.
    /// </summary>
    public class QuestTestFixesTests
    {
        [Test]
        public void Codes_and_rule_ids_are_never_shown_as_words()
        {
            Assert.AreEqual(HintTexts.NotNow, HintTexts.Readable("NOT_ALLOWED"));
            Assert.AreEqual(HintTexts.NotNow, HintTexts.Readable("SOME_NEW_CODE:x"));
            Assert.AreEqual("", HintTexts.Readable(""));
            Assert.AreEqual("Ask the nurse first.", HintTexts.Readable("Ask the nurse first."), "a sentence passes through");
            Assert.AreEqual("Critical error (fails the case): ward tick false.",
                ResultsCardText.Clean("Critical error (fails the case): ward tick false. Rule RUBRIC.ward_tick_false [SR-2864]."));
            Assert.AreEqual("Important miss: late fasting not passed.", ResultsCardText.Clean("Important miss: late fasting not passed. Rule RUBRIC.late_fasting_not_passed [SR-2864]."));
            Assert.AreEqual("Plain line.", ResultsCardText.Clean("Plain line."));
        }

        [Test]
        public void A_panel_is_hidden_from_behind_and_shown_again_from_the_front()
        {
            var go = new GameObject("panel", typeof(Canvas));
            var eyes = new GameObject("eyes").transform;
            try
            {
                var front = go.AddComponent<FrontOnly>();
                front.Eyes = () => eyes;
                var canvas = go.GetComponent<Canvas>();
                eyes.position = new Vector3(0, 0, -1);                                       // in front: a canvas is read looking along its +Z
                front.Step();
                Assert.IsTrue(canvas.enabled);
                eyes.position = new Vector3(0, 0, 1);                                        // behind
                front.Step();
                Assert.IsFalse(canvas.enabled, "no mirrored text from behind");
                eyes.position = new Vector3(0, 0, -1);
                front.Step();
                Assert.IsTrue(canvas.enabled, "back when seen from the front");
                canvas.enabled = false;                                                      // hidden on purpose by its owner
                front.Step();
                Assert.IsFalse(canvas.enabled, "a panel hidden on purpose stays hidden");
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(eyes.gameObject); }
        }

        [Test]
        public void A_contextual_panel_belongs_to_its_entity_and_closes_beyond_three_metres()
        {
            Assert.IsFalse(ContextPanel.TooFar(new Vector3(0, 1.6f, 0), new Vector3(1.5f, 1f, 1.5f)));
            Assert.IsTrue(ContextPanel.TooFar(new Vector3(0, 1.6f, 0), new Vector3(3f, 1f, 1.5f)), "walked away: the panel closes instead of following");
        }

        [Test]
        public void The_briefing_shows_a_short_code_not_the_seed()
        {
            Assert.AreEqual("402-741", FlowPanel.ShortCode(3644180366348402741UL));
            Assert.AreEqual("000-042", FlowPanel.ShortCode(42UL));
        }

        [Test]
        public void A_doorways_static_twin_leaf_is_hidden_behind_the_working_door()
        {
            var bay = new GameObject("Door_CORRIDOR architecture").transform;                // the room the working door lives in
            var corridor = new GameObject("Door_PATIENT BAY architecture").transform;       // the other room's copy of the same doorway
            corridor.position = new Vector3(0, 0, .15f);
            var far = new GameObject("Door_OT architecture").transform;                      // another doorway, elsewhere
            far.position = new Vector3(6, 0, 0);
            try
            {
                foreach (var t in new[] { corridor, far })
                    foreach (var n in new[] { "Door leaf", "Pull handle", "Frame left" }) new GameObject(n).transform.SetParent(t, false);
                var pivot = new GameObject("Grabbable hinged door", typeof(Rigidbody), typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable));
                pivot.transform.SetParent(bay, false);
                var door = pivot.AddComponent<SwingDoor>();
                door.HideStaticTwins();
                Assert.IsFalse(corridor.Find("Door leaf").gameObject.activeSelf, "the twin leaf no longer stands in the opening");
                Assert.IsFalse(corridor.Find("Pull handle").gameObject.activeSelf);
                Assert.IsTrue(corridor.Find("Frame left").gameObject.activeSelf, "the frame stays");
                Assert.IsTrue(far.Find("Door leaf").gameObject.activeSelf, "another doorway is untouched");
            }
            finally { Object.DestroyImmediate(bay.gameObject); Object.DestroyImmediate(corridor.gameObject); Object.DestroyImmediate(far.gameObject); }
        }
    }
}
