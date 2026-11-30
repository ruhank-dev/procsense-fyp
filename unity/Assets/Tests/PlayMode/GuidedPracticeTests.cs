using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProcSense.Core;
using ProcSense.Core.Actions;
using ProcSense.Core.Content;
using ProcSense.VR.Bridge;
using ProcSense.VR.Interaction;
using ProcSense.VR.Settings;
using ProcSense.VR.UI.Training;
using UnityEngine;

namespace ProcSense.Tests.PlayMode
{
    /// <summary>
    /// Guided practice and the guidance arrow (owner's request after the Quest test of 23 November 2026): a correct step is kept; a refused or out-of-order step is marked and undone so the
    /// trainee continues from the last correct action; a hint is never a mistake; the examination is never rewound; the arrow points at the person who carries the next step, steps aside when
    /// the trainee arrives, and is absent in the examination.
    /// </summary>
    public class GuidedPracticeTests
    {
        private static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        private static IContentReader Real() => new CompositeContentReader(new FileContentReader(Path.Combine(Repo, "content")), new FileContentReader(Path.Combine(Repo, "tests", "fixtures")));

        private SimulationHost _host;
        private GuidedPractice _guided;
        private GameObject _head;

        private void Start(SessionMode mode)
        {
            TestHostHygiene.DestroyLeftoverHost();
            _host = new GameObject("guided host").AddComponent<SimulationHost>();
            _host.AutoTick = false;
            _host.SaveLogOnDestroy = false;
            _host.StartSession("VAR-S1-A", 42, mode, Real());
            var content = _host.Content;
            _host.Session.Checker = new Session.CheckSource(content, () => ProcSense.Core.Workflow.Subsystems.Default(content));
            ModeGate.SessionProvider = () => _host.Session;
            _head = new GameObject("head");
            _guided = new GameObject("guided").AddComponent<GuidedPractice>();
            _guided.Host = () => _host;
            _guided.Playing = () => true;
            _guided.Head = () => _head.transform;
            _guided.Guide = TrainingGuide.Load(new FileContentReader(Path.Combine(Repo, "content")));
            _guided.Settle();
        }

        [TearDown]
        public void TearDown()
        {
            if (_guided != null) Object.DestroyImmediate(_guided.gameObject);
            if (_head != null) Object.DestroyImmediate(_head);
            if (_host != null) Object.DestroyImmediate(_host.gameObject);
            ModeGate.SessionProvider = () => SimulationHost.Instance != null ? SimulationHost.Instance.Session : null;
            GameSettings.Update(d => { d.guidedPractice = true; d.guidanceArrow = true; });
        }

        private static SimAction Act(string verb, string key = null, string value = null) =>
            new SimAction(verb, "patient", Channel.Vr, key == null ? new Dictionary<string, string>() : new Dictionary<string, string> { [key] = value });

        private void Do(SimAction a) { ActionGateway.Apply(_host, a, ActionSource.Menu); _guided.Settle(); }

        [Test]
        public void A_correct_step_is_kept_and_a_wrong_one_is_undone_back_to_the_last_correct_action()
        {
            Start(SessionMode.Practice);
            Assert.AreEqual("path.0", _guided.Current, "the case's own path, step by step (Quest test 29 Nov 2026: the board, the hint and the guidance follow the same path)");
            Do(Act("introduce_self"));
            Do(Act("ask_identity"));
            Assert.IsEmpty(_guided.Mistakes, "correct steps are kept");
            string identityStep = _guided.Current;
            Assert.AreEqual("path.2", identityStep);
            string state = _host.Session.Observable.Hash();
            int count = _host.Session.Log.Count, facts = _host.Session.Observable.DisclosedFacts.Count;

            Do(Act("confirm_identity"));                                                     // before the wristband and the notes: the engine refuses
            Assert.AreEqual(1, _guided.Mistakes.Count, "the wrong step is marked");
            Assert.IsFalse(_guided.Mistakes[0].Undone, "a refusal changed nothing, so nothing is undone");
            Assert.IsFalse(_host.Session.Observable.IdentityConfirmed, "the patient is as after the last correct action");
            Assert.AreEqual(facts, _host.Session.Observable.DisclosedFacts.Count);
            Assert.AreEqual(count + 1, _host.Session.Log.Count, "the refusal stays in the record for the board's explanation");
            Assert.IsNotEmpty(_host.Session.LastRejection);
            StringAssert.StartsWith("Not quite: ", _guided.LastMessage);
            StringAssert.DoesNotMatch("[A-Z]{3,}_[A-Z]", _guided.LastMessage, "no codes in what the trainee reads");
            Assert.AreEqual(identityStep, _guided.Current, "still on the same step");

            foreach (var v in new[] { "read_wristband", "open_notes", "confirm_identity" }) Do(Act(v));
            Assert.AreEqual(1, _guided.Mistakes.Count, "doing it right afterwards is not a mistake");
            Assert.IsTrue(_host.Session.Observable.IdentityConfirmed);
            Assert.AreNotEqual(identityStep, _guided.Current, "on to the next step");

            // an accepted action that counts against the trainee is undone: ticking the fasting line without checking it
            string log = _host.Session.Log.Hash(); state = _host.Session.Observable.Hash(); count = _host.Session.Log.Count;
            Do(Act("tick_ward_item", "item", "fasting"));
            Assert.AreEqual(2, _guided.Mistakes.Count, _guided.LastMessage);
            Assert.IsTrue(_guided.Mistakes[1].Undone);
            Assert.AreEqual(count, _host.Session.Log.Count, "undone");
            Assert.AreEqual(log, _host.Session.Log.Hash(), "back exactly to the last correct action");
            Assert.AreEqual(state, _host.Session.Observable.Hash());
            StringAssert.DoesNotContain("RUBRIC", _guided.LastMessage);
        }

        [TestCase("VAR-S1-A_correct")]
        [TestCase("VAR-S2-B_correct")]
        public void A_correct_run_is_never_sent_back(string golden)
        {
            string script = File.ReadAllText(Path.Combine(Repo, "tests", "golden", golden + ".actions.json"));
            var header = MiniJson.Parse(File.ReadAllText(Path.Combine(Repo, "tests", "golden", golden + ".expected.json"))) as Dictionary<string, object>;
            Start(SessionMode.Practice);
            _host.StartSession((string)header["case"], ulong.Parse((string)header["seed"]), SessionMode.Practice, Real());
            var content = _host.Content;
            _host.Session.Checker = new Session.CheckSource(content, () => ProcSense.Core.Workflow.Subsystems.Default(content));
            _guided.Settle();
            foreach (var a in ProcSense.Core.Replay.ActionScript.Parse(script))
            {
                _host.Tick(a.T - _host.Session.Clock.SimSeconds);
                Do(a.Action);
            }
            Assert.IsEmpty(_guided.Mistakes, golden + ": " + string.Join(" | ", _guided.Mistakes.Select(m => m.Verb + " at " + m.StepId + ": " + m.Reason)));
        }

        [Test]
        public void A_hint_is_never_a_mistake_and_the_examination_is_never_rewound()
        {
            Start(SessionMode.Practice);
            Do(Act("request_hint"));
            Assert.IsEmpty(_guided.Mistakes);
            Object.DestroyImmediate(_guided.gameObject); Object.DestroyImmediate(_head); Object.DestroyImmediate(_host.gameObject);

            Start(SessionMode.Assessment);
            int count = _host.Session.Log.Count;
            Do(Act("confirm_identity"));
            Assert.IsEmpty(_guided.Mistakes, "no guided practice in the examination");
            Assert.AreEqual(count + 1, _host.Session.Log.Count, "the examination keeps every action");
        }

        [Test]
        public void With_the_setting_off_nothing_is_undone()
        {
            GameSettings.Update(d => d.guidedPractice = false);
            Start(SessionMode.Practice);
            int count = _host.Session.Log.Count;
            Do(Act("confirm_identity"));
            Assert.IsEmpty(_guided.Mistakes);
            Assert.AreEqual(count + 1, _host.Session.Log.Count);
        }

        [Test]
        public void The_arrow_points_at_the_patient_for_bedside_work_and_steps_aside_on_arrival()
        {
            // Quest test 29 Nov 2026, second round: "I want to move around and do the work where it happens". Bedside work is done in the patient's window (walk there, pull the trigger);
            // the stand screen keeps its own work (orders, results, letting time pass).
            Start(SessionMode.Practice);
            var patient = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            patient.transform.position = new Vector3(3, 1, 3);
            Interactable.Mark(patient, "patient");
            var stand = new GameObject("stand screen under test");
            stand.transform.position = new Vector3(-3, 1.2f, -3);
            stand.AddComponent<ProcSense.VR.Views.TabletView>();
            var arrowGo = new GameObject("arrow under test");
            var arrow = arrowGo.AddComponent<GuidanceArrow>();
            try
            {
                arrow.Head = () => _head.transform;
                arrow.Playing = () => true;
                arrow.Objective = () => _guided.Current;
                arrow.Guide = _guided.Guide;
                arrow.Catalogue = InteractionCatalogue.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "interactions.json")));
                _head.transform.position = new Vector3(0, 1.6f, 0);
                arrow.Step(0f);
                Assert.AreEqual(patient.GetComponent<Interactable>(), arrow.Target, "the patient carries the step");
                Assert.AreEqual(patient.GetComponent<Interactable>().PanelAnchor, arrow.TargetPoint);
                Assert.IsTrue(arrow.ArrowShown && arrow.MarkerShown);
                StringAssert.StartsWith("Next · the patient: ", arrow.Line);
                StringAssert.IsMatch(@"step 1 of \d+", arrow.Line, "one action at a time (Quest test 27 Nov): the case's whole path");
                StringAssert.Contains("go to the patient, point at them and pull the trigger, then press “Introduce yourself”", arrow.Line);
                Assert.IsFalse(GuidanceArrow.NextAtStand, "not the stand screen's work");
                Assert.AreEqual("admission", GuidanceArrow.PlaceTabId);
                StringAssert.Contains("Introduce yourself", GuidanceArrow.Explain(), "the hint says the same step");

                _head.transform.position = new Vector3(2.5f, 1.6f, 2.5f);                    // arrived
                arrow.Step(0f);
                Assert.IsFalse(arrow.ArrowShown, "the arrow steps aside");
                Assert.IsTrue(arrow.MarkerShown, "the marker stays above the patient");

                Object.DestroyImmediate(_guided.gameObject); Object.DestroyImmediate(_head); Object.DestroyImmediate(_host.gameObject);
                Start(SessionMode.Assessment);
                arrow.Objective = () => "G-S1-IDENTITY";
                arrow.Step(0f);
                Assert.IsFalse(arrow.ArrowShown || arrow.MarkerShown, "never in the examination");
            }
            finally { Object.DestroyImmediate(patient); Object.DestroyImmediate(arrowGo); Object.DestroyImmediate(stand); }   // nothing of this test may keep updating after it
        }
    }
}
