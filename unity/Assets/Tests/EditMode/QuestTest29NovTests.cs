using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProcSense.Core;
using ProcSense.Core.Actions;
using ProcSense.Core.Clinical;
using ProcSense.Core.Content;
using ProcSense.Core.Workflow;
using ProcSense.VR.Bridge;
using ProcSense.VR.UI.Tablet;
using ProcSense.VR.UI.Training;
using ProcSense.VR.Views;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    /// <summary>
    /// The fixes of the Quest test of 29 Nov 2026: everything is done on the stand screen (no menus over people), the form keyboard's keys do not overlap, the training board and hint follow
    /// the same path as the guidance, the guided path orders every test the case needs, and the guidance sees a colleague's checklist answer when the clock moves.
    /// </summary>
    public class QuestTest29NovTests
    {
        private static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        private static TabletLayout Layout => TabletLayout.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "tablet.json")));
        private static TrainingPaths Paths => TrainingPaths.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "training_paths.json")));

        [SetUp] public void Fresh() => CheckCache.Clear();

        private static Session NewSession(string id, out ContentPackage content)
        {
            content = ContentLoader.Load(new FileContentReader(Path.Combine(Repo, "content")), new[] { id }, new[] { id });
            var c = content;
            return new Session(content.Cases[id], 42, SessionMode.Practice, Subsystems.Default(content)) { Checker = new Session.CheckSource(c, () => Subsystems.Default(c)) };
        }

        [Test]
        public void The_form_keyboard_has_every_key_in_its_own_place()
        {
            var keys = WorldKeyboard.Layout();
            for (int i = 0; i < keys.Count; i++)
                for (int j = i + 1; j < keys.Count; j++)
                    Assert.IsFalse(keys[i].Rect.Overlaps(keys[j].Rect), keys[i].Key + " overlaps " + keys[j].Key);   // the "/" lay over the "l" (Quest test 29 Nov)
            var all = keys.Select(k => k.Key).ToList();
            foreach (var needed in new[] { "l", "/", "-", ".", ",", "=", ":", "0", "9" }) Assert.Contains(needed, all);
            Assert.AreEqual(all.Count, all.Distinct().Count(), "each key once");
            Assert.IsTrue(keys.All(k => k.Rect.xMin >= 0 && k.Rect.xMax <= WorldKeyboard.Width && k.Rect.yMax <= WorldKeyboard.Height - 72), "inside the keyboard, above its bottom row");
        }

        [Test]
        public void Every_step_of_every_guided_path_is_a_button_or_form_on_the_stand_screen()
        {
            var layout = Layout;
            var missing = new List<string>();
            foreach (var kv in Paths.Cases)
                foreach (var step in kv.Value)
                    if (step.Verb != "wait" && layout.Locate(step.Verb, step.Params) == null) missing.Add(kv.Key + ": " + step.Verb + " " + string.Join(",", step.Params.Keys));
            Assert.IsEmpty(missing, "made only from the menus over people before the Quest test of 29 Nov");
        }

        [Test]
        public void A_scan_is_ordered_with_its_trip_on_the_stand_screen_and_a_plain_test_on_the_test_form()
        {
            var layout = Layout;
            var scan = layout.Locate("order_investigation", new Dictionary<string, string> { ["test"] = "ct", ["mode"] = "trolley", ["escort"] = "porter,nurse", ["monitoring"] = "full", ["oxygen"] = "true", ["accompany"] = "false" });
            Assert.IsNotNull(scan);
            Assert.AreEqual("orders", scan.Value.Tab.Id);
            StringAssert.StartsWith("Order a scan", scan.Value.Entry.Label);
            var blood = layout.Locate("order_investigation", new Dictionary<string, string> { ["test"] = "fbc" });
            Assert.AreEqual("Order a test", blood.Value.Entry.Label);
            Assert.AreEqual("Introduce yourself", layout.Locate("introduce_self", new Dictionary<string, string>()).Value.Entry.Label);
        }

        [Test]
        public void The_guided_path_orders_and_reads_every_test_the_case_needs()
        {
            var s = NewSession("SC-7", out var content);
            var recorded = Paths.For("SC-7");
            Assert.IsFalse(recorded.Any(p => p.Verb == "order_investigation" && p.Params["test"] == "fbc"), "the recorded run leaves the blood count out (SC-7 scored 77 when followed)");
            var full = TrainingPaths.WithNeededTests(recorded, s.NeededTests, id => content.Investigations.Find(id));
            foreach (var test in s.NeededTests)
            {
                Assert.IsTrue(full.Any(p => p.Verb == "order_investigation" && p.Params["test"] == test), test + " ordered");
                Assert.IsTrue(full.Any(p => p.Verb == "view_result" && p.Params["test"] == test), test + " read");
            }
            int order = full.FindIndex(p => p.Verb == "order_investigation" && p.Params["test"] == "fbc");
            Assert.AreEqual("take_sample", full[order + 1].Verb, "a blood test is taken in its tube");
            Assert.AreEqual(content.Investigations.Find("fbc").Tube, full[order + 1].Params["tube"]);
            int dip = full.FindIndex(p => p.Verb == "order_investigation" && p.Params["test"] == "urine_dipstick");
            Assert.AreEqual("perform_bedside_test", full[dip + 1].Verb, "a bedside test is done at the bedside");
            int decide = full.FindIndex(p => p.Verb == "decide_ready");
            Assert.IsTrue(full.FindLastIndex(p => p.Verb == "view_result") < decide, "every result is read before the readiness decision");
            Assert.AreEqual(recorded.Count + 2 * 4 + 4, full.Count, "four tests: order, sample or bedside test, and reading each");
        }

        [Test]
        public void A_path_that_ends_in_a_postponement_is_left_as_it_is()
        {
            var s = NewSession("SC-6", out var content);
            var recorded = Paths.For("SC-6");
            Assert.AreSame(recorded, TrainingPaths.WithNeededTests(recorded, s.NeededTests, id => content.Investigations.Find(id)));
        }

        [Test]
        public void The_imaging_answer_of_the_time_out_follows_whether_a_scan_report_was_seen()
        {
            var step = new PathStep { Verb = "checklist_item" };
            step.Params["item"] = TrainingPaths.ImagingItem; step.Params["phase"] = "time_out"; step.Params["response"] = TrainingPaths.ImagingAnswer;
            var s = NewSession("SC-7", out _);
            Assert.AreEqual("na", TrainingPaths.Resolve(step, s).Params["response"], "no scan seen: not applicable");
            var plain = new PathStep { Verb = "introduce_self" };
            Assert.AreSame(plain, TrainingPaths.Resolve(plain, s));
        }

        [Test]
        public void A_refused_step_is_asked_again_once_the_simulated_clock_has_moved()
        {
            var s = NewSession("SC-7", out _);
            var act = new SimAction("not_a_registered_verb", "patient", Channel.Vr, new Dictionary<string, string>());
            CheckCache.Check(s, act, 0f);
            CheckCache.Check(s, act, 0f);
            Assert.AreEqual(1, CheckCache.EngineCalls);
            s.Tick(CheckCache.RetryRefusedAfter + .5);   // a colleague answers on the clock, with no new log entry; the frame clock has not moved (a test, or time passing)
            CheckCache.Check(s, act, 0f);
            Assert.AreEqual(2, CheckCache.EngineCalls, "asked again: the wait may be over");
        }

        [Test]
        public void The_training_board_lists_the_case_path_step_by_step_with_its_stand_screen_tab()
        {
            var s = NewSession("SC-6", out _);
            try
            {
                TrainingBoardText.Paths = Paths;
                var guide = TrainingGuide.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "training_guide.json")));
                var m = TrainingBoardText.Build(s, guide);
                var steps = m.AllSteps.ToList();
                Assert.AreEqual(Paths.For("SC-6").Count, steps.Count, "every step of the path, no more (the board had the 45-step walkthrough for a 13-step case)");
                Assert.AreEqual("path.0", m.ObjectiveId);
                StringAssert.Contains("“Admission” tab", m.Objective);
                StringAssert.Contains("Introduce yourself", m.Objective);
                s.Apply(new SimAction("introduce_self", "patient", Channel.Vr, new Dictionary<string, string>()));
                m = TrainingBoardText.Build(s, guide);
                Assert.AreEqual("path.1", m.ObjectiveId, "the next step once the first is done");
                Assert.AreEqual("done", m.AllSteps.First().State);
            }
            finally { TrainingBoardText.Paths = null; }
        }
    }
}
