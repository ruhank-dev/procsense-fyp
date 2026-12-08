#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProcSense.Core;
using ProcSense.VR.ActionEmitters;
using ProcSense.VR.Bridge;
using ProcSense.VR.Boot;
using ProcSense.VR.Diagnostics;
using ProcSense.VR.Flow;
using ProcSense.VR.Interaction;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace ProcSense.Tests.PlayMode
{
    /// <summary>
    /// Audit probe (30 Nov 2026, second pass), explicit, not a regression test. A first-person walkthrough of one training session from start to end, recorded from a scripted
    /// eye-height camera (1.62 m) that walks the bay: the player greets and identifies the patient, reads the wristband, opens the notes, carries the SpO2 probe and the BP cuff to the patient
    /// with a real XR hand interactor, takes readings, then submits. Every row press and grab goes through the real app; each caption states what the engine's log recorded (accepted or refused).
    /// No human player, no headset; nothing composited. Output: DEMO_DIR/frames, captions.tsv, capture_log.txt.
    /// </summary>
    public class AuditPovWalkthrough
    {
        private static string Env(string k, string d = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        private const float EyeHeight = 1.62f;

        private int _frame, _w, _h;
        private Camera _cam;
        private RenderTexture _rt;
        private Texture2D _tex;
        private string _frames;
        private readonly StringBuilder _captions = new StringBuilder();
        private readonly StringBuilder _log = new StringBuilder();
        private PerfToggles _toggles;
        private PerfPreset _preset;
        private Vector3 _eye, _look;
        private float _floorY;

        private static string RoomAt(Vector3 p) => p.x < 2.5f ? "PatientBay" : (p.x > 6.5f && p.z > 4.2f && p.z < 6.3f ? "OT" : "Corridor");

        private void Save()
        {
            var prev = RenderTexture.active; RenderTexture.active = _rt; _tex.ReadPixels(new Rect(0, 0, _w, _h), 0, 0); _tex.Apply(); RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(_frames, "f" + _frame.ToString("00000") + ".jpg"), _tex.EncodeToJPG(90));
            _frame++;
        }

        private IEnumerator Step(Action each = null)
        {
            _cam.transform.SetPositionAndRotation(_eye, Quaternion.LookRotation((_look - _eye).normalized, Vector3.up));
            _toggles.Apply(_preset, _cam, RoomAt(_eye));
            each?.Invoke();
            _cam.Render(); yield return null; _cam.Render();
            Save();
        }

        /// <summary>Stand and look for the given seconds; the caption covers exactly these frames.</summary>
        private IEnumerator Look(string caption, float seconds, Func<Vector3> target, Action each = null)
        {
            int start = _frame, n = Mathf.Max(1, Mathf.RoundToInt(seconds * 30f));
            Vector3 from = _look;
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(i / Mathf.Max(1f, n * 0.35f)));
                _look = Vector3.Lerp(from, target(), k);
                yield return Step(each);
            }
            Cap(caption, start);
        }

        private void Cap(string caption, int start)
        {
            if (!string.IsNullOrEmpty(caption)) _captions.Append(start).Append('\t').Append(_frame - 1).Append('\t').Append(caption.Replace("\t", " ").Replace("\n", " ")).Append('\n');
        }

        /// <summary>Walk to a standing point at eye height (about 1.1 m/s), turning toward the target while walking.</summary>
        private IEnumerator Walk(string caption, Vector3 to, Func<Vector3> target)
        {
            to.y = _floorY + EyeHeight;
            Vector3 from = _eye; float dist = Vector3.Distance(new Vector3(from.x, 0, from.z), new Vector3(to.x, 0, to.z));
            int start = _frame, n = Mathf.Max(20, Mathf.RoundToInt(dist / 1.1f * 30f));
            Vector3 lookFrom = _look;
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.SmoothStep(0, 1, i / (float)(n - 1));
                _eye = Vector3.Lerp(from, to, t); _eye.y = to.y + Mathf.Sin(i * 0.33f) * 0.008f;
                _look = Vector3.Lerp(lookFrom, target(), Mathf.SmoothStep(0, 1, Mathf.Clamp01(t * 1.6f)));
                yield return Step();
            }
            Cap(caption, start);
        }

        private static Vector3 Centre(Interactable i)
        {
            var r = i.GetComponentInChildren<Renderer>();
            return r != null ? r.bounds.center : i.PanelAnchor.position;
        }

        private int AcceptedCount() => SimulationHost.Instance.Session.Log.Entries.Count(e => e.Accepted);
        private string LastOutcome(int before)
        {
            var es = SimulationHost.Instance.Session.Log.Entries;
            if (es.Count == 0) return "nothing logged";
            var e = es[es.Count - 1];
            return e.Accepted ? "the engine accepted it" : "the engine refused it";
        }

        /// <summary>Opens the entity's panel, finds the row for the verb in any group, presses it, and shows what happened. Returns whether a row was found.</summary>
        private IEnumerator Do(Interactable ent, string verb, string what, Func<Vector3> lookAtPerson, Action<bool> done = null)
        {
            var panel = ContextPanel.Toggle(ent);
            if (panel == null) { _log.AppendLine("no panel for " + ent.EntityType); done?.Invoke(false); yield break; }
            ContextRow found = null; int groups = InteractionCatalogue.Current.Entities[ent.EntityType].Groups.Count;
            for (int g = 0; g < groups && found == null; g++) { panel.ShowGroup(g); found = panel.Rows.FirstOrDefault(r => r.Entry.Verb == verb && !r.Entry.HasForm); }
            if (found == null) { _log.AppendLine("row not found: " + ent.EntityType + " " + verb); ContextPanel.Open?.Close(); done?.Invoke(false); yield break; }
            yield return Look($"Opens the {ent.EntityType}'s menu and looks for: {what}.", 1.6f, () => panel.transform.position);
            int before = SimulationHost.Instance.Session.Log.Entries.Count; bool avail = found.Available; string reason = found.Reason;
            panel.Press(found);
            string outcome = avail ? LastOutcome(before) : "greyed out: " + reason;
            _log.AppendLine($"PRESS {ent.EntityType} {verb} available={avail} -> {outcome}; status '{panel.Status}'");
            yield return Look($"Presses '{found.Entry.Label}': {outcome}.", 2.6f, lookAtPerson);
            if (ContextPanel.Open != null) ContextPanel.Open.Close();
            done?.Invoke(true);
        }

        private IEnumerator Grab(string sensor, Interactable patient, string label)
        {
            var binding = UnityEngine.Object.FindObjectsByType<SensorAttachment>(FindObjectsSortMode.None).FirstOrDefault(s => s.BuildAction().Params["sensor"] == sensor);
            if (binding == null) { _log.AppendLine("no sensor binding " + sensor); yield break; }
            var grab = binding.GetComponent<XRGrabInteractable>();
            Vector3 home = binding.transform.position;
            yield return Walk($"Walks to the {label} on the trolley.", home + (_eye - home).normalized * 0.7f, () => home);
            yield return Look($"The {label}: picked up with the hand.", 1.0f, () => home);
            var hand = new GameObject("Audit hand").AddComponent<XRDirectInteractor>(); hand.interactionManager = grab.interactionManager;
            var target = binding.Destination.attachTransform;
            hand.transform.SetPositionAndRotation(home, binding.transform.rotation);
            grab.interactionManager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
            _log.AppendLine($"grab {sensor}: selected={grab.interactorsSelecting.Contains(hand)}");
            Vector3 hp = home; int start = _frame; int n = 75;
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.SmoothStep(0, 1, i / (float)(n - 1));
                hp = Vector3.Lerp(home, target.position + new Vector3(0.01f, 0, 0), t);
                hand.transform.SetPositionAndRotation(hp, Quaternion.Slerp(binding.transform.rotation, target.rotation, t));
                _eye = Vector3.Lerp(_eye, new Vector3(Mathf.Lerp(_eye.x, target.position.x - 0.0f, 0.02f), _eye.y, Mathf.Lerp(_eye.z, target.position.z - 0.0f, 0.02f)), 0.5f);
                _look = Vector3.Lerp(_look, hp, 0.12f);
                yield return Step();
            }
            Cap($"Carries the {label} to the patient.", start);
            int before = SimulationHost.Instance.Session.Log.Entries.Count;
            grab.interactionManager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
            start = _frame;
            for (int i = 0; i < 45; i++) { _look = Vector3.Lerp(_look, target.position, 0.1f); yield return Step(); }
            bool logged = SimulationHost.Instance.Session.Log.Entries.Count > before;
            _log.AppendLine($"release {sensor}: attached={binding.Attached} newLogEntries={logged} last={LastOutcome(before)}");
            Cap(binding.Attached ? $"Releases it on the patient: the {label} snaps on, the engine accepted attach." : $"Releases it near the patient: it did not attach ({LastOutcome(before)}).", start);
            UnityEngine.Object.Destroy(hand.gameObject);
        }

        [UnityTest, Explicit("audit pov walkthrough"), Timeout(14400000)]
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
            GameObject go = null;
            try
            {
                TestHostHygiene.DestroyRoomLeftovers();
                ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = false;
                SimulationHost.SessionsDirectoryOverride = Path.Combine(Application.temporaryCachePath, "audit_pov");
                BootLoader.MenuStartsSession = true;
                UnityEngine.Random.InitState(20261130);
                yield return SceneManager.LoadSceneAsync("Boot");
                yield return EditorXRTestEnvironment.EnsureSimulator();
                for (int i = 0; i < 150; i++) yield return null;
                var mainCam = Camera.main != null ? Camera.main : UnityEngine.Object.FindFirstObjectByType<Camera>();
                Vector3 head = mainCam != null ? mainCam.transform.position : new Vector3(1.8f, 1.6f, -1.5f);
                Vector3 headFwd = mainCam != null ? mainCam.transform.forward : Vector3.forward;
                go = new GameObject("AuditCamera"); _cam = go.AddComponent<Camera>(); _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 1000f; _cam.fieldOfView = 75f; _cam.aspect = (float)_w / _h; _cam.targetTexture = _rt;
                go.AddComponent<UniversalAdditionalCameraData>().antialiasing = AntialiasingMode.None; _cam.enabled = false;
                foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (c != _cam) c.enabled = false;
                ContextPanel.HeadSource = () => _cam.transform;
                var installer = UnityEngine.Object.FindFirstObjectByType<MenuFlowInstaller>();
                for (int i = 0; i < 120 && (installer == null || installer.Flow == null); i++) { yield return null; installer = UnityEngine.Object.FindFirstObjectByType<MenuFlowInstaller>(); }
                Assert.IsNotNull(installer?.Flow, "the menu flow was not installed");
                var flow = installer.Flow; var host = SimulationHost.Instance; host.AutoTick = true;

                // the floor: lowest renderer under the patient bay head position
                var pat0 = Interactable.All.FirstOrDefault(i => i != null && i.EntityType == "patient");
                _floorY = 0f;
                if (Physics.Raycast(new Vector3(head.x, head.y + 0.5f, head.z), Vector3.down, out var hit, 5f)) _floorY = hit.point.y;
                _log.AppendLine($"simulator head {head} (y above floor {head.y - _floorY:0.00}); floor y {_floorY:0.00}; eye used {_floorY + EyeHeight:0.00}");
                _eye = new Vector3(head.x, _floorY + EyeHeight, head.z); _look = _eye + new Vector3(headFwd.x, 0, headFwd.z).normalized;
                Func<Vector3> menuPos = () => { var p = GameObject.Find("Game flow panel"); return p != null ? p.transform.position : _eye + _cam.transform.forward; };

                // ---- start: eye-height look around the bay, then the menu
                yield return Look("Start. First-person view, eye height 1.62 m, in the patient bay.", 2.5f, () => _eye + new Vector3(headFwd.x, 0, headFwd.z).normalized * 2f);
                var patient = Interactable.All.First(i => i != null && i.EntityType == "patient"); Vector3 pc = Centre(patient);
                yield return Look("Looks left toward the bed.", 2.2f, () => pc);
                yield return Look("Looks at the game menu in front of the player.", 2.0f, menuPos);
                flow.ChooseMode(SessionMode.Practice);
                yield return Look("Chooses Training mode.", 1.8f, menuPos);
                flow.ChooseSurgery("cholecystectomy", TrainingLevel.Beginner);
                yield return Look("Chooses the procedure: gallbladder removal (beginner).", 1.8f, menuPos);
                yield return Look("Briefing: the patient and the case drawn for this session.", 2.4f, menuPos);
                if (!flow.Begin()) _log.AppendLine("Begin failed: " + flow.Message);
                for (int i = 0; i < 60; i++) yield return null;
                patient = Interactable.All.First(i => i != null && i.EntityType == "patient"); pc = Centre(patient);
                _log.AppendLine("patient centre " + pc + " floorY " + _floorY);

                // ---- walk to the bedside
                Vector3 side = pc + (new Vector3(_eye.x, 0, _eye.z) - new Vector3(pc.x, 0, pc.z)).normalized * 1.25f;
                yield return Walk("The session starts. Walks to the patient's bedside.", side, () => pc);
                Func<Vector3> person = () => pc + Vector3.up * 0.25f;

                // ---- the first conversation tasks
                foreach (var t in new[] { ("introduce_self", "introduce yourself"), ("ask_identity", "ask the patient to state their name and date of birth"), ("read_wristband", "check the wristband"), ("open_notes", "open the patient's notes"), ("confirm_identity", "confirm identity"), ("ask_allergies", "ask about allergies"), ("ask_reason_for_admission", "ask why they are here") })
                    yield return Do(patient, t.Item1, t.Item2, person);

                // ---- the equipment, picked up and placed by hand
                yield return Grab("spo2", patient, "SpO2 probe");
                yield return Grab("nibp_cuff", patient, "blood-pressure cuff");
                yield return Walk("Returns to the bedside.", side, () => pc);
                foreach (var t in new[] { ("measure_nibp", "take the blood pressure"), ("measure_temperature", "take the temperature") })
                    yield return Do(patient, t.Item1, t.Item2, person);

                // ---- the monitor
                var mon = Interactable.All.FirstOrDefault(i => i != null && i.EntityType == "monitor");
                if (mon != null)
                {
                    Vector3 mc = Centre(mon);
                    Vector3 mpos = mc + (new Vector3(_eye.x, 0, _eye.z) - new Vector3(mc.x, 0, mc.z)).normalized * 1.3f;
                    yield return Walk("Walks to the monitor.", mpos, () => mc);
                    yield return Look("The monitor: what the readings taken so far look like.", 3.0f, () => mc);
                }

                // ---- another conversation and the doctor's menu
                yield return Walk("Back to the patient.", side, () => pc);
                foreach (var t in new[] { ("ask_responsible_adult", "ask who is the responsible adult"), ("ask_allergy_reaction", "ask what happens when allergic") })
                    yield return Do(patient, t.Item1, t.Item2, person);

                // ---- submit
                var o1 = flow.Submit(false); if (flow.Phase != MenuPhase.Results) flow.Submit(false);
                for (int i = 0; i < 90; i++) yield return null;
                yield return Look("Submits the patient: the results screen.", 5.0f, menuPos);
                _log.AppendLine("accepted log entries at end: " + AcceptedCount() + "; phase " + flow.Phase);
            }
            finally
            {
                File.WriteAllText(Path.Combine(dir, "captions.tsv"), _captions.ToString());
                File.WriteAllText(Path.Combine(dir, "capture_log.txt"), _log.ToString());
                Time.captureFramerate = 0;
                if (go != null) UnityEngine.Object.Destroy(go);
                if (_rt != null) UnityEngine.Object.Destroy(_rt);
                QualitySettings.SetQualityLevel(authored, true);
                SimulationHost.SessionsDirectoryOverride = null;
                ProcSense.VR.Login.DemoLoginSettings.LoginRequiredOverride = null;
                ContextPanel.HeadSource = () => Camera.main != null ? Camera.main.transform : null;
            }
        }
    }
}
#endif
