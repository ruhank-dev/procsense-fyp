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
