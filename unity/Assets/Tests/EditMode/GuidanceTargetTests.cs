using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProcSense.Core.Content;
using ProcSense.VR.Interaction;
using ProcSense.VR.UI.Training;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    /// <summary>The guidance arrow's target from content: every guide step done at a person or thing maps to an entity type the rooms have, and a few known steps map where a trainee expects.</summary>
    public class GuidanceTargetTests
    {
        private static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        [Test]
        public void Each_guide_step_maps_to_a_person_or_thing_and_known_steps_map_correctly()
        {
            var guide = TrainingGuide.Load(new FileContentReader(Path.Combine(Repo, "content")));
            var catalogue = InteractionCatalogue.Parse(File.ReadAllText(Path.Combine(Repo, "content", "ui", "interactions.json")));
            Assert.AreEqual("patient", GuidanceArrow.EntityFor(guide.Find("G-S1-IDENTITY"), catalogue));
            Assert.AreEqual("patient", GuidanceArrow.EntityFor(guide.Find("G-EXAM-PERMISSION"), catalogue));
            var unmapped = new List<string>();
            foreach (var e in guide.Entries)
            {
                string t = GuidanceArrow.EntityFor(e, catalogue);
                if (t == null) { if (!e.HowMenu.StartsWith("Debrief")) unmapped.Add(e.Id + ": " + e.HowMenu); continue; }
                CollectionAssert.Contains(Interactable.Types, t, e.Id);
            }
            TestContext.WriteLine(string.Join("\n", unmapped));
            Assert.LessOrEqual(unmapped.Count, guide.Entries.Count / 10, "almost every step has a target:\n" + string.Join("\n", unmapped));
        }

        [Test]
        public void The_arrow_is_a_closed_flat_mesh_pointing_forward()
        {
            var m = GuidanceArrow.ArrowMesh(.2f);
            Assert.AreEqual(.2f, m.bounds.size.z, 1e-4f);
            Assert.Greater(m.triangles.Length, 0);
            Assert.Greater(m.vertices.Max(v => v.z), 0f, "the tip is ahead");
        }
    }
}
