using NUnit.Framework;
using ProcSense.VR.Interaction;
using TMPro;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    public class TheatreHandoverPointTests
    {
        [Test]
        public void With_no_session_it_says_there_is_nothing_to_hand_over()
        {
            var go = new GameObject("handover", typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable));
            try
            {
                var text = new GameObject("t").AddComponent<TextMeshPro>();
                var p = go.AddComponent<TheatreHandoverPoint>(); p.Configure(text);
                Assert.AreEqual(TheatreHandoverPoint.Idle, text.text);
                p.Press(null);
                StringAssert.Contains("No patient", text.text); Assert.IsFalse(p.Armed);
                Object.DestroyImmediate(text.gameObject);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void The_point_gets_one_sign_and_one_floor_ring_without_a_collider_and_the_ring_says_waiting_or_done()
        {
            var go = new GameObject("handover", typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable));
            try
            {
                var p = go.AddComponent<TheatreHandoverPoint>();
                p.Dress(); p.Dress();
                Assert.AreEqual(1, go.GetComponentsInChildren<TextMeshPro>().Length, "one sign");
                Assert.AreEqual(TheatreHandoverPoint.SignText, p.Sign.text);
                Assert.That(p.Sign.transform.position.y, Is.GreaterThan(1.8f), "the sign is above head height");
                Assert.IsNull(p.Ring.GetComponent<Collider>(), "the ring must not block the hand ray or the player");
                Assert.AreEqual(TheatreHandoverPoint.Done, TheatreHandoverPoint.RingColour(true, true, 0));
                Assert.AreEqual(TheatreHandoverPoint.Neutral, TheatreHandoverPoint.RingColour(false, false, 0));
                Assert.AreNotEqual(TheatreHandoverPoint.RingColour(false, true, 0f), TheatreHandoverPoint.RingColour(false, true, .5f), "it pulses while a patient can be handed over");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
