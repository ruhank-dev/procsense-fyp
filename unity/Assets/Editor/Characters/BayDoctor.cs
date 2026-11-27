using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProcSense.EditorTools
{
    /// <summary>
    /// P3-INT-04: stands a Rocketbox doctor in the patient bay, beside the charting counter and turned toward the bed, so the trainee can walk up and address them (escalation, review, decisions).
    /// The name "Doctor at the bay" is what InteractableBinder's "Doctor*" rule marks; the runtime gives them a CharacterPresenter. Idempotent: run again to move them. Batch: -executeMethod ProcSense.EditorTools.BayDoctor.Place (Unity closed).
    /// </summary>
    public static class BayDoctor
    {
        const string Name = "Doctor at the bay";
        /// <summary>How far a standing person must be from where the player arrives in the room.</summary>
        public const float SpawnClearance = 1.2f;

        /// <summary>The name of a visible mesh within 0.4 m (sideways) of the spot between knee and head height, or null. Walls, the floor and the ceiling are skipped.</summary>
        private static string Visible(Vector3 p)
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                var b = r.bounds; if (r is SkinnedMeshRenderer || b.size.x > 3.5f || b.size.z > 3.5f || b.min.y > 1.6f || b.max.y < .25f) continue;
                if (r.name == "Floor" || r.name.Contains("trim")) continue;
                float dx = Mathf.Max(b.min.x - p.x, 0, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.z, 0, p.z - b.max.z);
                if (dx * dx + dz * dz < .4f * .4f) return r.name;
            }
            return null;
        }

        public static void Place()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/PatientBay.unity", OpenSceneMode.Single);
            var old = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == Name); if (old != null) Object.DestroyImmediate(old.gameObject);
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var records = all.FirstOrDefault(t => t.name == "charting_counter"); var bed = all.FirstOrDefault(t => t.name == "Bed");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{RocketboxSetup.Prefabs}/RB_Medical_Male_01.prefab");
            if (records == null || bed == null || prefab == null) { Debug.LogError("[BayDoctor] charting counter, bed or doctor prefab missing"); return; }

            var bedCentre = bed.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; }).center;
            var from = new Vector3(records.position.x, 0, records.position.z); var toBed = new Vector3(bedCentre.x, 0, bedCentre.z) - from;
            Physics.SyncTransforms(); Debug.Log($"[BayDoctor] records {records.position:F2} bed {bedCentre:F2}");
            // The bay is about 5 m by 4 m (x -2.5..2.5, z -2.0..2.0, the charting counter against the south wall); the walls have no collider, so a ring search once put him outside the room.
            // These spots were read off the top-down map (BayMap): open floor beside the bed, clear of the curtain, bin and plants. Take the first one that is clear of furniture.
            Vector3? spot = null;
            // Quest test 27 Nov: the first spot was 0.2 m from the default spawn, so the player started inside the doctor. The player's arrival anchors must stay clear (1.2 m).
            var arrivals = all.Where(t => t.name.StartsWith("Anchor_LOC-BAY")).Select(t => new Vector3(t.position.x, 0, t.position.z)).ToList();
            var npcPaths = all.Where(t => t.name.StartsWith("ANCHOR_")).Select(t => new Vector3(t.position.x, 0, t.position.z)).ToList();   // where the visiting nurse walks and stands
            // Every open floor spot of the bay on a 15 cm grid, nearest to the charting counter first (the counter is where the doctor belongs).
            var grid = new System.Collections.Generic.List<Vector3>();
            for (float gx = -2.3f; gx <= 2.31f; gx += .15f) for (float gz = -1.85f; gz <= 1.86f; gz += .15f) grid.Add(new Vector3(gx, 0, gz));
            foreach (var p in grid.OrderBy(q => (q - from).magnitude))
            {
                var nearArrival = arrivals.FirstOrDefault(a => (a - p).magnitude < SpawnClearance);
                if (nearArrival != default) continue;
                if (npcPaths.Any(a => (a - p).magnitude < 1f)) continue;
                var hits = Physics.OverlapCapsule(p + Vector3.up * .3f, p + Vector3.up * 1.6f, .35f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.name != "Floor" && h.name != "Patient room exposure trim").ToArray();   // the floor and the lighting trim span the room; they are not furniture
                var blockedBy = Visible(p);   // the sink, wall units and other meshes have no collider: a person must not stand inside any visible mesh either
                if (hits.Length == 0 && blockedBy == null && (new Vector3(bedCentre.x, 0, bedCentre.z) - p).magnitude > 1.1f) { spot = p; break; }
            }
            if (spot == null) { Debug.LogError("[BayDoctor] no clear spot beside the counter"); return; }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = Name; go.transform.SetPositionAndRotation(spot.Value, Quaternion.LookRotation(new Vector3(bedCentre.x, 0, bedCentre.z) - spot.Value));
            go.GetComponent<Animator>().runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<AnimatorController>($"{RocketboxSetup.Ctrl}/RB_Idle_Loop.controller");
            var legacy = go.GetComponent<ProcSense.VR.Views.StaffIdleView>(); if (legacy != null) Object.DestroyImmediate(legacy);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log($"[BayDoctor] placed at {spot.Value:F2}, records {records.position:F2}, bed {bedCentre:F2}");
        }
    }
}
