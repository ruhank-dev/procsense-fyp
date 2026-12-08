using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProcSense.Core.Actions;
using ProcSense.VR.Bridge;
using ProcSense.VR.Performance;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProcSense.Tests.PlayMode
{
    public sealed class PerformanceSceneTests
    {
        [SetUp] public void On() { ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = false; ActionPerformer.Enabled = true; }
        [TearDown] public void Off() { ActionPerformer.Enabled = false; ConversationScene.Instance?.Close(); ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = null; }
        [UnityTearDown] public IEnumerator Cleanup() => EditorXRTestEnvironment.Cleanup();

        private static IEnumerator Boot()
        {
            yield return SceneManager.LoadSceneAsync("Boot");
            yield return EditorXRTestEnvironment.EnsureSimulator();
            SimulationHost.Instance.AutoTick = false; SimulationHost.Instance.SaveLogOnDestroy = false;
            SimulationHost.Instance.StartSession("VAR-S1-A", 42, ProcSense.Core.SessionMode.Practice);
            for (int i = 0; i < 3; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator A_cannula_is_actually_placed_on_the_arm_and_stays_until_a_new_session()
        {
            yield return Boot();
            var performer = ActionPerformer.Instance;
            Assert.IsNotNull(performer, "the performer is installed with the app");
            int before = performer.Performed;
            performer.OnApplied(new SimAction("request_iv_access", "patient"), new ActionOutcome());
            float deadline = Time.realtimeSinceStartup + 20;
            while (performer.Performed == before && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreEqual(PerformanceKind.Cannulate, performer.Current?.Kind, "the cannulation is playing");
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.name.StartsWith("Performed ")), "equipment is in the trainee's hand");
            while (performer.Current != null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNull(performer.Current, "it finishes");
            Assert.AreEqual(1, performer.Kept.Count(k => k != null && k.name == "Cannula in place"));
            Assert.IsFalse(Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Any(c => c.transform.root.name.StartsWith("Performed ")), "props never block a ray");
            SimulationHost.Instance.StartSession("VAR-S1-A", 43, ProcSense.Core.SessionMode.Practice);
            yield return null; yield return null;
            Assert.AreEqual(0, performer.Kept.Count(k => k != null));
        }

        [UnityTest]
        public IEnumerator Asking_the_patient_opens_a_conversation_scene_with_choices_that_act_through_the_engine()
        {
            yield return Boot();
            var host = SimulationHost.Instance;
            var outcome = host.Apply(new SimAction("introduce_self", "patient", Channel.Vr));
            Assert.IsTrue(outcome.Accepted, outcome.RejectReason);
            yield return null; yield return null;
            var scene = ConversationScene.Instance;
            Assert.IsTrue(ConversationScene.IsOpen, "a conversation opened");
            Assert.AreEqual("patient", scene.Role);
            Assert.IsNotNull(scene.Character, "the patient is the one talked to");
            Assert.IsTrue(scene.Lines.Any(l => l.who == "You"), "what the trainee said is shown");
            Assert.Greater(scene.Choices.Count, 0, "the next things to say are offered");
            int log = host.Session.Log.Count;
            var choice = Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None).First(b => b.GetComponent<ProcSense.VR.Interaction.ContextButtonEmitter>() != null && b.transform.root == scene.transform.root);
            choice.onClick.Invoke();
            Assert.AreEqual(log + 1, host.Session.Log.Count, "a choice is a real action decided by the engine");
            scene.Close();
            Assert.IsFalse(ConversationScene.IsOpen);
        }

        [UnityTest]
        public IEnumerator A_new_line_updates_only_the_transcript_and_clicking_a_character_shows_its_own_options()
        {
            yield return Boot();
            var host = SimulationHost.Instance;
            Assert.IsTrue(host.Apply(new SimAction("introduce_self", "patient", Channel.Vr)).Accepted);
            yield return null; yield return null;
            var scene = ConversationScene.Instance;
            var card = scene.Card;
            Assert.IsNotNull(card);
            scene.Add("Nurse", "The theatre is ready for her.");
            Assert.AreSame(card, scene.Card, "a character's line does not rebuild the card");
            StringAssert.Contains("The theatre is ready for her.", scene.Transcript);
            var panel = ProcSense.VR.Interaction.ContextPanel.Toggle(scene.Character);         // the trainee clicks the patient
            yield return null;
            Assert.IsFalse(ConversationScene.IsOpen, "the dialogue card steps aside");
            Assert.IsNotNull(panel, "the patient's own window lists its options");
            Assert.Greater(panel.Rows.Count, 0);
            panel.Close();
        }

        [UnityTest]
        public IEnumerator The_scene_closes_when_a_new_session_starts()
        {
            yield return Boot();
            Assert.IsTrue(SimulationHost.Instance.Apply(new SimAction("introduce_self", "patient", Channel.Vr)).Accepted);
            yield return null; yield return null;
            Assert.IsTrue(ConversationScene.IsOpen);
            SimulationHost.Instance.StartSession("VAR-S1-A", 44, ProcSense.Core.SessionMode.Practice);
            yield return null; yield return null;
            Assert.IsFalse(ConversationScene.IsOpen);
        }

        [UnityTest]
        public IEnumerator The_scene_closes_when_the_trainee_walks_away_or_nothing_happens_for_a_while()
        {
            yield return Boot();
            var host = SimulationHost.Instance;
            Assert.IsTrue(host.Apply(new SimAction("introduce_self", "patient", Channel.Vr)).Accepted);
            yield return null; yield return null;
            var scene = ConversationScene.Instance;
            Assert.IsTrue(ConversationScene.IsOpen);
            var head = ActionPerformer.HeadSource();
            Assert.IsNotNull(head);
            var patient = scene.Character;
            var where = patient.transform.position;
            patient.transform.position = head.position + new Vector3(ConversationScene.WalkAway + 3f, 0, 0);   // the trainee is now well away from the patient
            yield return null;
            Assert.IsFalse(ConversationScene.IsOpen, "walking away closes the scene");
            patient.transform.position = where;
            scene.Open("patient", patient);
            Assert.IsTrue(ConversationScene.IsOpen);
            typeof(ConversationScene).GetField("_lastActivity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(scene, Time.unscaledTime - ConversationScene.IdleSeconds - 1f);           // as if nothing was said for longer than the idle limit
            yield return null;
            Assert.IsFalse(ConversationScene.IsOpen, "a quiet scene closes by itself");
        }

        [UnityTest]
        public IEnumerator The_examination_offers_every_choice_without_greying_any()
        {
            yield return Boot();
            int practice = ConversationScene.ChoicesFor("patient").Count;
            SimulationHost.Instance.StartSession("VAR-S1-A", 42, ProcSense.Core.SessionMode.Assessment);
            yield return null; yield return null;
            Assert.IsFalse(ProcSense.VR.Bridge.ModeGate.PracticeAids, "an assessment has no practice aids");
            int exam = ConversationScene.ChoicesFor("patient").Count;
            Assert.Greater(exam, 0);
            Assert.GreaterOrEqual(exam, practice, "nothing is filtered out in the examination, so the choices give no hint");
        }

        [UnityTest]
        public IEnumerator Speaking_opens_the_scene_with_the_person_spoken_to_and_shows_the_words_once()
        {
            yield return Boot();
            var before = ProcSense.VR.Settings.GameSettings.Current.interactionMode;
            ProcSense.VR.Settings.InteractionMode.Set(ProcSense.VR.Settings.InteractionModeSetting.Voice);
            try
            {
                var scene = ConversationScene.Instance;
                Assert.IsFalse(ConversationScene.IsOpen);
                scene.OnSpoken("Hello, I'm one of the doctors. Can I check your name?", null);
                Assert.IsTrue(ConversationScene.IsOpen, "speech alone opens the scene, no menu needed");
                Assert.AreEqual("patient", scene.Role);
                Assert.AreEqual("Hello, I'm one of the doctors. Can I check your name?", scene.Lines.Last().text, "the spoken words, as said");
                scene.OnVerbal(new SimAction("introduce_self", "patient", Channel.Vr), PerformanceTable.For(new SimAction("introduce_self", "patient")));
                Assert.AreEqual(1, scene.Lines.Count(l => l.who == "You"), "the action the sentence started does not repeat it");
                scene.OnSpoken("Sister, is the theatre ready?", "nurse");
                Assert.AreEqual("nurse", scene.Role, "talking to someone else moves the scene to them");
                Assert.IsTrue(ShowsChoicesButton(), "voice mode offers 'Show choices instead'");
                scene.ChoicesInVoiceMode = true; scene.Redraw();
                yield return null;                                                              // the old card is destroyed at the end of the frame
                Assert.IsFalse(ShowsChoicesButton(), "after switching, the choices are buttons");
            }
            finally { ProcSense.VR.Settings.InteractionMode.Set(before); }
        }

        private static bool ShowsChoicesButton() =>
            Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None).Any(t => t.text == "Show choices instead" && t.transform.root == ConversationScene.Instance.transform.root);

        [UnityTest]
        public IEnumerator A_decision_plays_a_cinematic_card()
        {
            yield return Boot();
            var performer = ActionPerformer.Instance;
            performer.OnApplied(new SimAction("postpone", "patient"), new ActionOutcome());
            float deadline = Time.realtimeSinceStartup + 10;
            while (!Cinematic.BarsShown && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(Cinematic.BarsShown);
            while (performer.Current != null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNull(performer.Current);
        }
    }
}
