using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProcSense.Core.Logging;
using ProcSense.VR.Content;
using ProcSense.VR.Interaction;
using ProcSense.VR.UI.Training;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    /// <summary>Quest test of 27 Nov 2026: guidance one action at a time, and contextual panels that never stand inside the patient or the bed.</summary>
    public class StepByStepGuidanceTests
    {
        private static TrainingGuide Guide => TrainingGuide.Load(UnityContentReader.ForThisPlatform());
        private static InteractionCatalogue Catalogue => InteractionCatalogue.Current;

        private static LogEntry Did(string verb, Dictionary<string, string> p = null) =>
            new LogEntry(0, 0, verb, p ?? new Dictionary<string, string>(), true, "", new List<string>());

        [Test]
        public void The_identity_step_is_five_buttons_in_the_order_of_a_correct_run()
        {
            var actions = TrainingBoardText.Actions(Guide, "G-S1-IDENTITY", Catalogue).Select(a => a.Verb).ToList();
            CollectionAssert.AreEqual(new[] { "introduce_self", "ask_identity", "read_wristband", "open_notes", "confirm_identity" }, actions);
        }

        [Test]
        public void The_next_action_skips_what_the_log_already_holds_and_counts_its_place()
        {
            var log = new List<LogEntry> { Did("introduce_self"), Did("ask_identity") };
            var next = TrainingBoardText.NextAction(Guide, "G-S1-IDENTITY", Catalogue, log, out int index, out int count);
            Assert.AreEqual("read_wristband", next.Verb);
            Assert.AreEqual(3, index);
            Assert.AreEqual(5, count);
        }

        [Test]
        public void A_refused_action_is_not_counted_as_done()
        {
            var log = new List<LogEntry> { new LogEntry(0, 0, "introduce_self", new Dictionary<string, string>(), false, "X", new List<string>()) };
            Assert.AreEqual("introduce_self", TrainingBoardText.NextAction(Guide, "G-S1-IDENTITY", Catalogue, log, out _, out _).Verb);
        }

        [Test]
        public void An_action_made_through_a_form_stays_next_until_the_step_closes()
        {
            var log = new List<LogEntry> { Did("examine", new Dictionary<string, string> { { "region", "heart" } }) };
            var next = TrainingBoardText.NextAction(Guide, "G-EXAM-REGIONS", Catalogue, log, out _, out _);
            Assert.IsNotNull(next);
            Assert.AreEqual("examine", next.Verb);
        }

        [Test]
        public void A_form_action_carries_what_the_guide_says_to_choose()
        {
            var examine = TrainingBoardText.Actions(Guide, "G-EXAM-REGIONS", Catalogue).Single();
            StringAssert.Contains("region by region", TrainingBoardText.Detail(Guide, "G-EXAM-REGIONS", examine, Catalogue));
            var ask = TrainingBoardText.Actions(Guide, "G-S1-IDENTITY", Catalogue)[1];
            Assert.AreEqual("", TrainingBoardText.Detail(Guide, "G-S1-IDENTITY", ask, Catalogue), "nothing more is said about it");
        }

        [Test]
        public void Every_goal_of_the_guide_names_at_least_one_button()
        {
            foreach (var e in Guide.Entries.Where(x => x.Kind == "goal"))
                Assert.IsNotEmpty(TrainingBoardText.Actions(Guide, e.Id, Catalogue), e.Id + ": " + e.HowMenu);
        }

        [Test]
        public void The_panel_takes_the_nearest_clear_spot_between_the_eyes_and_the_entity()
        {
            var head = new Vector3(0f, 1.6f, 0f);
            var anchor = new Vector3(0f, .9f, 1.2f);   // a patient's head on the bed in front
            // everything farther than 0.65 m ahead is "inside the bed"
            var (pos, rot) = PanelPlacement.PlaceClear(anchor, head, (p, r) => p.z > .65f);
            Assert.LessOrEqual(pos.z, .65f);
            Assert.Greater(pos.z, .3f, "still in front of the eyes");
            Assert.Greater(pos.y, 1.2f, "at eye-to-chest height, above the bed");
            Assert.Greater(Vector3.Dot(rot * Vector3.forward, Vector3.forward), .7f, "it faces away from the eyes, so its front is read");
        }

        [Test]
        public void With_nothing_clear_the_old_spot_is_kept()
        {
            var head = new Vector3(0f, 1.6f, 0f);
            var anchor = new Vector3(0f, .9f, 1.2f);
            var (pos, _) = PanelPlacement.PlaceClear(anchor, head, (p, r) => true);
            var (old, _) = PanelPlacement.Place(anchor, head, PanelPlacement.PhysicsWall);
            Assert.AreEqual(old, pos);
        }
    }
}
