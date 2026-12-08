using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProcSense.Core.Actions;
using ProcSense.VR.Interaction;
using ProcSense.VR.Performance;
using ProcSense.VR.Settings;

namespace ProcSense.Tests.EditMode
{
    public sealed class PerformanceTests
    {
        /// <summary>Verbs another view already animates (the cuff, the sensors, the wristband nurse, transport, waiting): they need no entry.</summary>
        private static readonly HashSet<string> ShownElsewhere = new HashSet<string> { "measure_nibp", "attach_sensor", "detach_sensor", "read_wristband", "request_transport", "time_skip", "wait" };

        [Test]
        public void Every_action_of_the_catalogue_is_performed_somehow_and_none_is_just_a_tick()
        {
            var verbs = InteractionCatalogue.Current.Entries.Values.Select(e => e.Verb).Distinct().ToList();
            Assert.Greater(verbs.Count, 40);
            var missing = verbs.Where(v => !ShownElsewhere.Contains(v) && PerformanceTable.For(new SimAction(v, "patient")) == null).ToList();
            CollectionAssert.IsEmpty(missing, "actions with no animation, scene or card");
        }

        [Test]
        public void A_physical_action_gets_equipment_and_a_body_target_and_a_conversation_names_who_is_talked_to()
        {
            var cannula = PerformanceTable.For(new SimAction("request_iv_access", "patient"));
            Assert.AreEqual(PerformanceKind.Cannulate, cannula.Kind); Assert.AreEqual(BodyTarget.Finger, cannula.Target);   // the back of the hand Assert.IsTrue(cannula.Persistent);
            Assert.AreEqual(PerformanceKind.Inject, PerformanceTable.For(new SimAction("request_medication", "patient")).Kind);
            Assert.AreEqual(PerformanceKind.Thermometer, PerformanceTable.For(new SimAction("measure_temperature", "patient")).Kind);
            Assert.AreEqual("anaesthetist", PerformanceTable.For(new SimAction("tell_anaesthetist", "patient")).Role);
            Assert.AreEqual(PerformanceKind.Decision, PerformanceTable.For(new SimAction("postpone", "patient")).Kind);
            var urine = PerformanceTable.For(new SimAction("perform_bedside_test", "patient", Channel.Vr, new Dictionary<string, string> { { "test", "urine_pregnancy" } }));
            Assert.AreEqual(PerformanceKind.Sample, urine.Kind, "a urine test is a sample pot, not a finger prick");
        }

        [Test]
        public void Every_conversation_has_several_wordings_and_the_same_one_is_never_said_twice_in_a_row()
        {
            foreach (var verb in PerformanceTable.Verbs.Where(v => PerformanceTable.For(new SimAction(v, "patient")).Kind == PerformanceKind.Converse))
            {
                Assert.IsTrue(Phrasebook.Has(verb) || verb == "ask", verb + " has no wording");
                string last = null;
                for (int i = 0; i < 12; i++)
                {
                    string said = Phrasebook.Say(new SimAction(verb, "patient", Channel.Vr, new Dictionary<string, string> { { "topic", "pain" } }));
                    Assert.IsFalse(string.IsNullOrWhiteSpace(said), verb);
                    Assert.AreNotEqual(last, said, verb + " repeated");
                    last = said;
                }
            }
            var action = new SimAction("ask_allergies", "patient");
            Assert.AreEqual(Phrasebook.SayOnce(action), Phrasebook.SayOnce(action), "the dialogue request and the card show the same words for one action");
        }

        [Test]
        public void Voice_needs_a_sign_in_and_menus_never_do()
        {
            var allowed = InteractionMode.VoiceAllowed; var ask = InteractionMode.RequestSignIn;
            var before = GameSettings.Current.interactionMode;
            try
            {
                bool signedIn = false;
                InteractionMode.VoiceAllowed = () => signedIn;
                InteractionMode.RequestSignIn = null;
                InteractionMode.Set(InteractionModeSetting.Menu);
                Assert.IsFalse(InteractionMode.TrySet(InteractionModeSetting.Voice));
                Assert.IsFalse(InteractionMode.Voice);
                StringAssert.Contains("Sign in", InteractionMode.Notice);
                System.Action pending = null;
                InteractionMode.RequestSignIn = closed => pending = closed;
                Assert.IsFalse(InteractionMode.TrySet(InteractionModeSetting.Voice));
                Assert.IsNotNull(pending, "choosing voice opens the sign-in");
                signedIn = true; pending();
                Assert.IsTrue(InteractionMode.Voice, "signed in: voice is on");
                Assert.IsTrue(InteractionMode.TrySet(InteractionModeSetting.Menu), "a signed-in person can still play with menus");
                Assert.IsFalse(InteractionMode.Voice);
                InteractionMode.Set(InteractionModeSetting.Voice); signedIn = false;
                Assert.IsFalse(InteractionMode.Voice, "a stored voice choice without a sign-in plays with menus");
            }
            finally { InteractionMode.VoiceAllowed = allowed; InteractionMode.RequestSignIn = ask; InteractionMode.Set(before); }
        }

        [Test]
        public void The_trainee_has_many_wordings_and_the_patients_name_is_filled_in_or_left_out_cleanly()
        {
            var many = Phrasebook.Generated();
            Assert.GreaterOrEqual(many.Count, 20, "the wordings file is read");
            Assert.IsTrue(many.Values.All(v => v.Length >= 6), "every conversation has at least six wordings");
            var before = Phrasebook.PatientName;
            try
            {
                Phrasebook.PatientName = () => "Mrs Khan";
                Assert.AreEqual("Hello Mrs Khan, how are you?", Phrasebook.Fill("Hello {name}, how are you?"));
                StringAssert.StartsWith("Good ", Phrasebook.Fill("{greeting}, {name}."));
                Phrasebook.PatientName = () => "";
                Assert.AreEqual("Hello, how are you?", Phrasebook.Fill("Hello {name}, how are you?"));
                Assert.AreEqual("Thank you. That matches.", Phrasebook.Fill("Thank you, {name}. That matches."));
                Assert.AreEqual("Can you hear me?", Phrasebook.Fill("{name}, can you hear me?"));
            }
            finally { Phrasebook.PatientName = before; }
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 40; i++) seen.Add(Phrasebook.Say(new ProcSense.Core.Actions.SimAction("ask_allergies", "patient")));
            Assert.GreaterOrEqual(seen.Count, 5, "forty questions about allergies use at least five different wordings");
        }
    }
}
