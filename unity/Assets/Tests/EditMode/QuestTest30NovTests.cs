using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProcSense.VR.Interaction;
using ProcSense.VR.UI.Tablet;
using ProcSense.VR.UI.Training;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    /// <summary>
    /// The second round of the Quest test of 29 Nov 2026 ("I only sit in front of the stand and press buttons; I want to move around"): the stand screen keeps its own work, every other action
    /// is done in the window of the person or thing that carries it, forms open in that window, and the ward checklist is ticked on the board.
    /// </summary>
    public class QuestTest30NovTests
    {
        private static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        private static TabletLayout Layout => TabletLayout.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "tablet.json")));
        private static InteractionCatalogue Catalogue => InteractionCatalogue.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "interactions.json")));
        private static readonly HashSet<string> InTheGame = new HashSet<string> { "patient", "doctor", "anaesthetist", "porter", "monitor", "records", "theatre_team" };   // no nurse stands in the bay

        private static StepPlace Place(string verb, Dictionary<string, string> p, HashSet<string> present = null) =>
            StepPlace.For(verb, p ?? new Dictionary<string, string>(), Catalogue, Layout, t => (present ?? InTheGame).Contains(t));

        [Test]
        public void Bedside_work_is_done_at_the_person_and_the_stand_keeps_orders_results_and_waiting()
        {
            var intro = Place("introduce_self", null);
            Assert.AreEqual(StepPlace.Kind.Entity, intro.Where);
            CollectionAssert.Contains(intro.EntityTypes, "patient");
            Assert.AreEqual("Introduce yourself", intro.Button);

            var escalate = Place("escalate", new Dictionary<string, string> { ["role"] = "senior", ["s"] = "x", ["b"] = "y", ["a"] = "z", ["r"] = "w" });
            Assert.AreEqual(StepPlace.Kind.Entity, escalate.Where);
            CollectionAssert.Contains(escalate.EntityTypes, "doctor");
            Assert.IsTrue(escalate.HasForm);

            Assert.AreEqual(StepPlace.Kind.Stand, Place("order_investigation", new Dictionary<string, string> { ["test"] = "fbc" }).Where);
            Assert.AreEqual(StepPlace.Kind.Stand, Place("view_result", new Dictionary<string, string> { ["test"] = "fbc" }).Where);
            Assert.AreEqual(StepPlace.Kind.Stand, Place("time_skip", new Dictionary<string, string> { ["minutes"] = "30" }).Where);
        }

        [Test]
        public void With_nobody_there_the_ward_list_is_ticked_on_the_board_and_other_work_falls_back_to_the_stand()
        {
            Assert.AreEqual(StepPlace.Kind.WardBoard, Place("tick_ward_item", new Dictionary<string, string> { ["item"] = "fasting" }).Where, "no nurse in the bay");
            var withoutAnaesthetist = new HashSet<string>(InTheGame); withoutAnaesthetist.Remove("anaesthetist");
            Assert.AreEqual(StepPlace.Kind.Entity, Place("assess_vte", new Dictionary<string, string> { ["items"] = "x" }).Where);
            Assert.AreEqual(StepPlace.Kind.Stand, Place("assess_vte", new Dictionary<string, string> { ["items"] = "x" }, withoutAnaesthetist).Where, "never a step with nowhere to do it");
        }

        [Test]
        public void Every_step_of_every_guided_path_has_a_place_to_be_done()
        {
            var paths = TrainingPaths.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "training_paths.json")));
            var nowhere = new List<string>();
            var counts = new Dictionary<StepPlace.Kind, int>();
            foreach (var kv in paths.Cases)
                foreach (var step in kv.Value.Where(s => s.Verb != "wait"))
                {
                    var place = Place(step.Verb, step.Params);
                    counts[place.Where] = counts.TryGetValue(place.Where, out var n) ? n + 1 : 1;
                    if (place.Where == StepPlace.Kind.None) nowhere.Add(kv.Key + ": " + step.Verb);
                }
            Assert.IsEmpty(nowhere);
            Assert.Greater(counts[StepPlace.Kind.Entity], counts[StepPlace.Kind.Stand], "most of the work is done at the people and things, not the stand");
        }

        [Test]
        public void A_window_does_not_offer_the_stand_screens_own_work()
        {
            var cat = Catalogue;
            Assert.IsTrue(cat.EntriesOf("doctor").Any(e => !ContextPanel.Offers(e)), "the doctor's orders are on the stand screen");
            Assert.IsTrue(cat.EntriesOf("doctor").Any(ContextPanel.Offers), "escalation stays with the doctor");
            Assert.IsTrue(cat.EntriesOf("patient").All(ContextPanel.Offers));
        }

        [Test]
        public void A_button_on_the_menu_card_wins_even_when_the_patient_is_nearer()
        {
            // Quest test 8 Dec 2026: the consent card stood half inside the patient and "Agree" opened her window instead
            Assert.IsTrue(InteractableSelector.ButtonWins(false, true, 1.2f, .8f), "the consent card's Agree");
            Assert.IsFalse(InteractableSelector.ButtonWins(false, false, 3f, 1f), "a screen far behind the doctor does not block the doctor");
            Assert.IsTrue(InteractableSelector.ButtonWins(true, false, 3f, 1f), "a button in the open window");
        }

        [Test]
        public void The_menu_card_stands_in_front_of_a_person_who_has_no_collider()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var patient = GameObject.CreatePrimitive(PrimitiveType.Cube); patient.transform.position = new Vector3(0, 1.5f, 1.2f); patient.transform.localScale = new Vector3(.6f, .6f, .6f);
            Object.DestroyImmediate(patient.GetComponent<Collider>());   // like a character: picked by its hitboxes, not physics
            try
            {
                var p = Interactable.Mark(patient, "patient");
                float clear = ProcSense.VR.Flow.MenuFlowInstaller.ClearDistance(new Vector3(0, 1.5f, 0), Vector3.forward, 1.5f, entities: new[] { p });
                Assert.That(clear, Is.LessThan(.9f), "in front of her near side (0.9 m), not through her");
                Assert.That(clear, Is.GreaterThanOrEqualTo(.6f), "never nearer than 0.6 m");
                Assert.AreEqual(1.5f, ProcSense.VR.Flow.MenuFlowInstaller.ClearDistance(new Vector3(0, 1.5f, 0), Vector3.back, 1.5f, entities: new[] { p }), 1e-4f, "nothing behind: the wanted distance");
            }
            finally { Object.DestroyImmediate(patient); }
        }

        [Test]
        public void Pointing_past_the_edge_of_a_big_box_at_a_small_thing_picks_the_small_thing()
        {
            // the trainee points over the patient at the monitor behind her (the click-through run of 30 Nov opened the patient). Since 1 Dec the boxes fit the body (Interactable.Hitboxes)
            // and the first box the ray touches is picked, so a ray that clears her body reaches the monitor.
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);   // the wall check ray-casts the physics world: a room left open by an earlier test must not be in it
            var patient = GameObject.CreatePrimitive(PrimitiveType.Cube); patient.transform.position = new Vector3(0, 1, 2); patient.transform.localScale = new Vector3(2f, 1f, 2f);
            var monitor = GameObject.CreatePrimitive(PrimitiveType.Cube); monitor.transform.position = new Vector3(.8f, 1.65f, 3.4f); monitor.transform.localScale = Vector3.one * .3f;
            var nurse = GameObject.CreatePrimitive(PrimitiveType.Cube); nurse.transform.position = new Vector3(0, 1, 6);
            try
            {
                var p = Interactable.Mark(patient, "patient"); var m = Interactable.Mark(monitor, "monitor"); var n = Interactable.Mark(nurse, "nurse");
                var all = new[] { p, m, n };
                var head = new Vector3(0, 1.6f, 0);
                Assert.AreSame(m, InteractableSelector.Pick(new Ray(head, (monitor.transform.position - head).normalized), all, out _), "pointed at the monitor");
                Assert.AreSame(p, InteractableSelector.Pick(new Ray(head, (patient.transform.position - head).normalized), all, out _), "pointed at the patient");
                Assert.AreSame(p, InteractableSelector.Pick(new Ray(new Vector3(0, 1, 0), Vector3.forward), all, out _), "the nearer of two straight ahead");
            }
            finally { Object.DestroyImmediate(patient); Object.DestroyImmediate(monitor); Object.DestroyImmediate(nurse); }
        }

        [Test]
        public void A_form_in_a_window_makes_the_same_action_as_the_stand_screen()
        {
            var layout = Layout;
            var examine = layout.Entries.First(e => e.Verb == "examine" && e.IsForm);
            var parent = new GameObject("form host", typeof(RectTransform));
            try
            {
                var form = new ActionForm(examine, parent.transform, 100, 600, 640, () => { }, () => { });
                var wanted = new Dictionary<string, string> { ["region"] = examine.Fields[0].Options.Last().Value };
                form.Set(wanted);
                var made = form.Params();
                var fill = TabletLayout.Fill(examine, "examine", made, f => Enumerable.Empty<TabletOption>());
                Assert.IsNotNull(fill, "the parameters are ones the stand screen's form could make");
                Assert.AreEqual(wanted["region"], made["region"]);

                var vte = layout.Entries.First(e => e.Verb == "assess_vte" && e.IsForm);
                var vteForm = new ActionForm(vte, parent.transform, 100, 600, 640, () => { }, () => { });
                string items = string.Join(",", vte.Fields[0].Items.Select((it, i) => it.Value + ":" + (i == 0 ? "yes" : "no")));
                vteForm.Set(new Dictionary<string, string> { ["items"] = items });
                Assert.AreEqual(items, vteForm.Params()["items"]);
                Assert.Greater(vteForm.Pages, 1, "a long list turns pages");
            }
            finally { Object.DestroyImmediate(parent); }
        }
    }
}
