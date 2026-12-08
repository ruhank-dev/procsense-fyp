using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProcSense.Core.Actions;
using ProcSense.VR.Bridge;
using ProcSense.VR.Interaction;
using ProcSense.VR.Performance;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProcSense.Tests.PlayMode
{
    /// <summary>
    /// Visual check of the action animations (DT-330): plays one action of every kind from the trainee's eye, standing at the bedside, and saves three frames of each (start, middle, end) as JPGs to
    /// BENCH_CLIP_DIR (python tools/ci/unity_check.py tests --platform PlayMode --filter PerformanceFrames --frames-dir performance). Explicit: never part of an ordinary run.
    /// </summary>
    public class PerformanceFrames
    {
        private static readonly (string name, SimAction action)[] Shots =
        {
            ("inject", new SimAction("request_medication", "patient")),
            ("cannulate", new SimAction("request_iv_access", "patient")),
            ("sample", new SimAction("take_sample", "patient")),
            ("send_sample", new SimAction("send_samples", "patient")),
            ("thermometer", new SimAction("measure_temperature", "patient")),
            ("glucose", new SimAction("perform_bedside_test", "patient")),
            ("oxygen", new SimAction("request_oxygen", "patient")),
            ("palpate", new SimAction("examine", "patient")),
            ("count_breaths", new SimAction("count_rr", "patient")),
            ("torch", new SimAction("airway_check", "patient")),
            ("sign", new SimAction("sign_consent", "patient")),
            ("tick", new SimAction("tick_ward_item", "patient")),
            ("review", new SimAction("open_notes", "patient")),
            ("phone", new SimAction("answer_phone", "patient")),
            ("decision", new SimAction("decide_ready", "patient")),
        };

        [UnityTest, Explicit("visual check, writes frames"), Timeout(1800000)]
        public IEnumerator Every_animation_kind_from_the_trainees_eye()
        {
            string dir = Environment.GetEnvironmentVariable("BENCH_CLIP_DIR");
            Assert.IsFalse(string.IsNullOrEmpty(dir), "set BENCH_CLIP_DIR (--frames-dir)");
            LogAssert.ignoreFailingMessages = true;
            ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = false;
            yield return SceneManager.LoadSceneAsync("Boot");
            yield return EditorXRTestEnvironment.EnsureSimulator();
            var host = SimulationHost.Instance;
            host.AutoTick = false; host.SaveLogOnDestroy = false;
            host.StartSession("VAR-S1-A", 42, ProcSense.Core.SessionMode.Practice);
            for (int i = 0; i < 60; i++) yield return null;

            var patient = Interactable.All.Where(i => i != null && i.EntityType == "patient" && i.isActiveAndEnabled).OrderByDescending(i => ActionPerformer.IsShown(i)).FirstOrDefault();
            Assert.IsNotNull(patient, "a patient in the scene");
            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) c.enabled = false;

            // the trainee's eye: at the side of the bed, level with the patient's chest, 0.8 m away and 0.55 m above it, looking at the chest
            var root = patient.transform;
            Transform Bone(HumanBodyBones b) => ActionPerformer.Bone(root, b);
            Debug.Log($"[PerformanceFrames] patient '{patient.name}' at {root.position}, head bone {(Bone(HumanBodyBones.Head) != null)}, forearm bone {(Bone(HumanBodyBones.LeftLowerArm) != null)}");
            Vector3 chest = Bone(HumanBodyBones.Chest) != null ? Bone(HumanBodyBones.Chest).position : root.position + Vector3.up * .8f;
            var (_, axis) = ActionPerformer.BodyFrame(root, chest + Vector3.up);
            var side = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(axis, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.ProjectOnPlane(axis, Vector3.up).normalized : Vector3.forward);
            var main = Camera.main != null ? Camera.main.transform.position : chest + side;
            if (Vector3.Dot(main - chest, side) < 0) side = -side;                              // the side the trainee starts on
            var eye = new GameObject("PerformanceEye");
            eye.transform.position = chest + side * .8f + Vector3.up * .55f;
            eye.transform.rotation = Quaternion.LookRotation(chest - eye.transform.position, Vector3.up);
            foreach (BodyTarget t in Enum.GetValues(typeof(BodyTarget))) { var (pt, bone) = ActionPerformer.Target(t, eye.transform); Debug.Log($"[PerformanceFrames] target {t}: {pt} bone {(bone != null ? bone.name : "none")} skin depth {ActionPerformer.LastSurfaceDepth:0.000}"); }
            var cam = eye.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f; cam.fieldOfView = 80f;
            const int W = 1280, H = 720;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.enabled = false;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var previousHead = ActionPerformer.HeadSource;
            ActionPerformer.HeadSource = () => eye.transform;
            bool wasEnabled = ActionPerformer.Enabled;
            ActionPerformer.Enabled = true;
            var performer = ActionPerformer.Instance;
            Assert.IsNotNull(performer);

            void Save(string file)
            {
                foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    if (!(t.name.StartsWith("Performed ") || t.name == "Oxygen mask on" || t.name == "Cannula in place")) continue;
                    var rs = t.GetComponentsInChildren<Renderer>(true);
                    var b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero);
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    Debug.Log($"[PerformanceFrames] {file}: {t.name} active {t.gameObject.activeInHierarchy} at {t.position.ToString("F3")} bounds {b.center.ToString("F3")} size {b.size.ToString("F3")} renderers {rs.Count(r => r.enabled)}/{rs.Length}");
                }
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToJPG(88));
            }

            int saved = 0;
            try
            {
                foreach (var (name, action) in Shots)
                {
                    int before = performer.Performed;
                    performer.OnApplied(action, new ActionOutcome());
                    float start = Time.realtimeSinceStartup, deadline = start + 30;
                    while (performer.Performed == before && Time.realtimeSinceStartup < deadline) yield return null;
                    float began = Time.realtimeSinceStartup;
                    for (int i = 0; i < 3; i++) yield return null;
                    Save(name + "_1_start.jpg"); saved++;
                    while (performer.Current != null && Time.realtimeSinceStartup - began < 1.2f) yield return null;
                    Save(name + "_2_middle.jpg"); saved++;
                    while (performer.Current != null && Time.realtimeSinceStartup < deadline) yield return null;
                    yield return null;
                    Save(name + "_3_end.jpg"); saved++;
                    Debug.Log($"[PerformanceFrames] {name}: {Time.realtimeSinceStartup - began:0.0} s");
                    if (ConversationScene.IsOpen) ConversationScene.Instance.Close();
                    for (int i = 0; i < 10; i++) yield return null;
                }
            }
            finally
            {
                ActionPerformer.HeadSource = previousHead;
                ActionPerformer.Enabled = wasEnabled;
                rt.Release();
                UnityEngine.Object.Destroy(eye);
            }
            Assert.AreEqual(Shots.Length * 3, saved);
        }
    }
}
