using NUnit.Framework;
using ProcSense.EditorTools;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProcSense.Tests.EditMode
{
    public class BedsideExtrasTests
    {
        [Test]
        public void The_bay_has_the_extra_equipment_beside_the_bed_not_inside_it()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.OpenScene(WorkspaceMenu.BayPath, OpenSceneMode.Single);
                var bay = BedsideExtrasSetup.Bay();
                Assert.IsNotNull(bay, "the bay and its bedside monitoring");
                var group = bay.transform.Find(BedsideExtrasSetup.Group);
                Assert.IsNotNull(group, "run ProcSense/Equipment/Add bedside extras");
                foreach (var id in BedsideExtrasSetup.Items)
                {
                    var item = group.Find(id);
                    Assert.IsNotNull(item, id);
                    Assert.That(item.localPosition.x, Is.LessThan(-.6f), id + " clears the bed (0.95 m wide at x 0)");
                }
            }
            finally { if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup); else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene); }
        }
    }
}
