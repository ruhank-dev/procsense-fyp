#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProcSense.Core;
using ProcSense.VR.Bridge;
using ProcSense.VR.Boot;
using ProcSense.VR.Diagnostics;
using ProcSense.VR.Flow;
using ProcSense.VR.Interaction;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProcSense.Tests.PlayMode
{
    /// <summary>
    /// Audit probe (30 Nov 2026), explicit, not a regression test. Runs the real app (Boot scene, real rooms, real MenuFlow, real contextual panels, real engine session) on the desktop and
    /// records what the player would see: frames to DEMO_DIR/frames, a caption list, and a log of every panel row (available or greyed, with the engine's reason) and every row pressed.
    /// The camera and the clicks are scripted (no human player, no headset); everything shown is produced by the running project. Nothing is faked or composited.
    /// </summary>
    public class AuditDemoCapture
    {
        private static string Env(string k, string d = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        private int _frame;
        private int _w, _h;
        private Camera _cam;
        private RenderTexture _rt;
        private Texture2D _tex;
        private string _frames;
        private readonly StringBuilder _captions = new StringBuilder();
        private readonly StringBuilder _log = new StringBuilder();
        private PerfToggles _toggles;
        private PerfPreset _preset;

        private void Save()
        {
            var prev = RenderTexture.active; RenderTexture.active = _rt; _tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0); _tex.Apply(); RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(_frames, "f" + _frame.ToString("00000") + ".jpg"), _tex.EncodeToJPG(90));
            _frame++;
        }

        private static string RoomAt(Vector3 p) => p.x < 2.5f ? "PatientBay" : (p.x > 6.5f && p.z > 4.2f && p.z < 6.3f ? "OT" : "Corridor");

        /// <summary>Holds the camera at a pose for the given seconds (30 fps), the world running; the caption covers exactly these frames.</summary>
        private IEnumerator Hold(string caption, float seconds, Func<(Vector3 pos, Vector3 look)> pose, Action each = null)
        {
            int start = _frame, n = Mathf.Max(1, Mathf.RoundToInt(seconds * 30f));
            for (int i = 0; i < n; i++)
            {
                var (p, l) = pose();
                _cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation((l - p).normalized, Vector3.up));
                _toggles.Apply(_preset, _cam, RoomAt(p));
                each?.Invoke();
                _cam.Render(); yield return null; _cam.Render();
                Save();
            }
            if (!string.IsNullOrEmpty(caption)) _captions.Append(start).Append('\t').Append(_frame - 1).Append('\t').Append(caption.Replace("\t", " ").Replace("\n", " ")).Append('\n');
        }

        private static Vector3 PanelCam(Transform panel, float back = 1.25f) => panel.position - panel.forward * back;

        [UnityTest, Explicit("audit demo capture"), Timeout(14400000)]
        public IEnumerator Capture()
        {
            string dir = Env("DEMO_DIR"); Assert.IsFalse(string.IsNullOrEmpty(dir), "set DEMO_DIR");
            _frames = Path.Combine(dir, "frames"); Directory.CreateDirectory(_frames);
            foreach (var f in Directory.GetFiles(_frames, "*.jpg")) File.Delete(f);
            _w = int.Parse(Env("DEMO_W", "1600")); _h = int.Parse(Env("DEMO_H", "900"));
            _preset = PerfPresets.All.First(p => p.Id == Env("DEMO_PRESET", "B87"));
            int authored = QualitySettings.GetQualityLevel(); QualitySettings.SetQualityLevel(2, true);
            LogAssert.ignoreFailingMessages = true;
            Time.captureFramerate = 30;
            _rt = new RenderTexture(_w, _h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            _tex = new Texture2D(_w, _h, TextureFormat.RGB24, false, false);
            _toggles = new PerfToggles();
            var inventory = new StringBuilder("[\n"); bool firstInv = true;
            try
            {
                // ---- part 1: the sign-in screen
                TestHostHygiene.DestroyRoomLeftovers();
                ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = true;
                UnityEngine.Random.InitState(20261130);
                yield return SceneManager.LoadSceneAsync("Boot");
                for (int i = 0; i < 90; i++) yield return null;
                var mainCam = Camera.main != null ? Camera.main : UnityEngine.Object.FindFirstObjectByType<Camera>();
                var go = new GameObject("AuditCamera"); _cam = go.AddComponent<Camera>(); _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 1000f; _cam.fieldOfView = 70f; _cam.aspect = (float)_w / _h; _cam.targetTexture = _rt;
                go.AddComponent<UniversalAdditionalCameraData>().antialiasing = AntialiasingMode.None; _cam.enabled = false;
                foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (c != _cam) c.enabled = false;
                Vector3 head = mainCam != null ? mainCam.transform.position : new Vector3(1.8f, 1.6f, -1.5f);
                Vector3 headFwd = mainCam != null ? mainCam.transform.forward : Vector3.forward;
                _log.AppendLine($"player head at start {head} facing {headFwd}");
                _toggles.Apply(_preset, _cam, "PatientBay");
                yield return Hold("1. App start: the sign-in screen the player sees first (real Boot scene).", 2.0f, () => (head, head + headFwd));
                UnityEngine.Object.Destroy(go);
                _log.AppendLine("login phase frames: " + _frame);

                // ---- part 2: the world
                TestHostHygiene.DestroyRoomLeftovers();
                ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = false;
                yield return SceneManager.LoadSceneAsync("Boot");
                yield return EditorXRTestEnvironment.EnsureSimulator();
                for (int i = 0; i < 150; i++) yield return null;
                mainCam = Camera.main != null ? Camera.main : UnityEngine.Object.FindFirstObjectByType<Camera>();
                head = mainCam != null ? mainCam.transform.position : head; headFwd = mainCam != null ? mainCam.transform.forward : headFwd;
                go = new GameObject("AuditCamera"); _cam = go.AddComponent<Camera>(); _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 1000f; _cam.fieldOfView = 70f; _cam.aspect = (float)_w / _h; _cam.targetTexture = _rt;
                go.AddComponent<UniversalAdditionalCameraData>().antialiasing = AntialiasingMode.None; _cam.enabled = false;
                foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (c != _cam) c.enabled = false;
                ContextPanel.HeadSource = () => _cam.transform;
                var installer = UnityEngine.Object.FindFirstObjectByType<MenuFlowInstaller>();
                for (int i = 0; i < 120 && (installer == null || installer.Flow == null); i++) { yield return null; installer = UnityEngine.Object.FindFirstObjectByType<MenuFlowInstaller>(); }
                Assert.IsNotNull(installer?.Flow, "the menu flow was not installed");
                var flow = installer.Flow; var host = SimulationHost.Instance;
                _log.AppendLine($"world: head {head}, phase {flow.Phase}");

                Func<(Vector3, Vector3)> panelPose = () =>
                {
                    var p = GameObject.Find("Game flow panel"); if (p == null) return (head, head + headFwd);
                    return (PanelCam(p.transform), p.transform.position);
                };
                Func<(Vector3, Vector3)> playerView = () => (head, head + headFwd);

                yield return Hold("2. After sign-in: the player's view of the patient bay with the game menu in front of them.", 2.5f, playerView);
                yield return Hold("3. Main menu: choose Training or Test/Examination mode.", 2.0f, panelPose);
                if (!flow.ChooseMode(SessionMode.Practice)) _log.AppendLine("ChooseMode failed: " + flow.Message);
                yield return Hold("4. Training mode chosen: pick the procedure (gallbladder removal or appendectomy).", 2.0f, panelPose);
                if (!flow.ChooseSurgery("cholecystectomy", TrainingLevel.Beginner)) _log.AppendLine("ChooseSurgery failed: " + flow.Message);
                yield return Hold("5. Briefing: the patient and the case drawn for this session.", 2.5f, panelPose);
                if (!flow.Begin()) _log.AppendLine("Begin failed: " + flow.Message);
                _log.AppendLine("after Begin phase " + flow.Phase);
                for (int i = 0; i < 60; i++) yield return null;
                yield return Hold("6. Session running: the player's view of the bay (patient, monitor, equipment).", 3.0f, playerView);

                // ---- part 3: every person and station that can be addressed
                var all = Interactable.All.Where(i => i != null && i.isActiveAndEnabled).ToList();
                _log.AppendLine("interactables: " + string.Join("; ", all.Select(i => i.EntityType + ":" + i.name + "@" + i.PanelAnchor.position.ToString("0.0"))));
                int n = 7;
                foreach (var type in new[] { "patient", "doctor", "monitor", "records", "nurse", "porter", "anaesthetist", "theatre_team" })
                {
                    var ent = all.FirstOrDefault(i => i.EntityType == type);
                    if (ent == null) { _log.AppendLine("no " + type + " in the loaded rooms"); continue; }
                    Vector3 anchor = ent.PanelAnchor.position;
                    var rend = ent.GetComponentInChildren<Renderer>(); if (rend != null) anchor = rend.bounds.center;
                    Vector3 toward = head - anchor; toward.y = 0; if (toward.sqrMagnitude < .01f) toward = Vector3.back; toward.Normalize();
                    Vector3 cpos = anchor + toward * 1.8f; cpos.y = Mathf.Clamp(head.y, 1.3f, 1.7f);
                    Func<(Vector3, Vector3)> pose = () => (cpos, anchor + Vector3.up * 0.1f);
                    yield return Hold($"{n}. {ent.VoiceName} ({type}): the player approaches.", 1.6f, pose); n++;
                    var panel = ContextPanel.Toggle(ent);
                    if (panel == null) { _log.AppendLine("panel did not open for " + type); continue; }
                    yield return Hold($"{n}. Click the {type}: a menu with only that role's actions opens. Greyed rows are refused by the engine for now.", 2.2f, pose); n++;
                    int groups = InteractionCatalogue.Current.Entities[type].Groups.Count;
                    for (int g = 0; g < groups; g++)
                    {
                        panel.ShowGroup(g);
                        int avail = panel.Rows.Count(r => r.Available);
                        if (!firstInv) inventory.Append(",\n"); firstInv = false;
                        inventory.Append($"  {{\"entity\":\"{type}\",\"group\":{g},\"rows_on_page\":{panel.Rows.Count},\"available\":{avail},\"rows\":[{string.Join(",", panel.Rows.Select(r => $"{{\"id\":\"{r.Entry.Id}\",\"verb\":\"{r.Entry.Verb}\",\"available\":{(r.Available ? "true" : "false")},\"reason\":\"{(r.Reason ?? "").Replace("\"", "'")}\",\"form\":{(r.Entry.HasForm ? "true" : "false")}}}"))}]}}");
                        if (g < 3) yield return Hold(null, 0.7f, pose);
                    }
                    panel.ShowGroup(0);
                    // press the first two available simple rows, then one greyed row
                    var pressable = panel.Rows.Where(r => r.Available && !r.Entry.HasForm).Take(2).ToList();
                    foreach (var row in pressable)
                    {
                        string before = row.Entry.Id;
                        panel.Press(row);
                        _log.AppendLine($"PRESS {type} {row.Entry.Id} verb={row.Entry.Verb} -> status '{panel.Status}'");
                        yield return Hold($"{n}. Pressed '{row.Entry.Label}': the engine accepted it ({row.Entry.Verb}); the person reacts and the status updates.", 2.6f, pose); n++;
                        if (ContextPanel.Open != panel) { panel = ContextPanel.Toggle(ent); if (panel == null) break; }
                    }
                    var grey = panel != null ? panel.Rows.FirstOrDefault(r => !r.Available && !r.Entry.HasForm) : null;
                    if (grey != null)
                    {
                        panel.Press(grey);
                        _log.AppendLine($"PRESS-GREYED {type} {grey.Entry.Id} verb={grey.Entry.Verb} reason='{grey.Reason}' -> status '{panel.Status}'");
                        yield return Hold($"{n}. A row the engine refuses right now ({grey.Entry.Label}): the reason is shown in words, nothing changes.", 2.4f, pose); n++;
                    }
                    if (ContextPanel.Open != null) ContextPanel.Open.Close();
                    yield return Hold(null, 0.4f, pose);
                }

                // ---- part 4: submit and the result
                var board = UnityEngine.Object.FindFirstObjectByType<ProcSense.VR.UI.Training.TrainingBoardView>();
                if (board != null)
                {
                    Vector3 bp = board.transform.position; Vector3 bc = bp - board.transform.forward * 1.3f;
                    yield return Hold($"{n}. The training board: current objective, progress and how-to (training mode only).", 3.0f, () => (bc, bp)); n++;
                }
                var o1 = flow.Submit(false);
                _log.AppendLine("Submit#1 phase " + flow.Phase + " armed " + flow.SubmitArmed + " accepted " + (o1 == null ? "null" : o1.Accepted.ToString()));
                if (flow.Phase != MenuPhase.Results) { var o2 = flow.Submit(false); _log.AppendLine("Submit#2 phase " + flow.Phase + " accepted " + (o2 == null ? "null" : o2.Accepted.ToString())); }
                for (int i = 0; i < 90; i++) yield return null;
                yield return Hold($"{n}. Submit the patient early: the results screen (score and grade) the trainee gets.", 4.0f, panelPose); n++;
                UnityEngine.Object.Destroy(go);
            }
            finally
            {
                inventory.Append("\n]\n");
                File.WriteAllText(Path.Combine(dir, "captions.tsv"), _captions.ToString());
                File.WriteAllText(Path.Combine(dir, "capture_log.txt"), _log.ToString());
                File.WriteAllText(Path.Combine(dir, "panel_inventory.json"), inventory.ToString());
                Time.captureFramerate = 0;
                if (_rt != null) UnityEngine.Object.Destroy(_rt);
                QualitySettings.SetQualityLevel(authored, true);
                ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = null;
                ContextPanel.HeadSource = () => Camera.main != null ? Camera.main.transform : null;
            }
        }
    }
}
#endif
