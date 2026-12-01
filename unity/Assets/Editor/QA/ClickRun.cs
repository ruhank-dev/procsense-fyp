using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProcSense.Core;
using ProcSense.VR.Bridge;
using ProcSense.VR.Flow;
using ProcSense.VR.Interaction;
using ProcSense.VR.UI.Training;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ProcSense.EditorTools.QA
{
    /// <summary>
    /// Quest test 30 Nov 2026: "you say it completes but when I try I can't complete it". The earlier runs pressed the action behind a button; this one plays a training case the way a
    /// trainee does in the headset, through the XR Device Simulator: walk up to the person or thing the guidance names (from where you stand), point the right controller at them and pull
    /// the trigger, click the lit button in their window, fill a form and click Send; at the stand screen click the lit tab and the lit button. Only the clinical choices on a form are filled
    /// in by the run (the guidance names them), and time is let pass the way the guidance says. Anything the hand could not do is written as a FAIL with what the ray was on.
    /// Start with <see cref="Start"/> in Play mode; poll <see cref="Report"/> (ends with "DONE").
    /// </summary>
    public static class ClickRun
    {
        public static string Report { get; private set; } = "";
        public static bool Running { get; private set; }

        private static readonly Stack<IEnumerator> Stack = new Stack<IEnumerator>();
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fails, _steps;
        private static bool _ok;   // the result of the last click or trigger

        public static void Start(string procedure, string caseId)
        {
            Report = ""; Log.Clear(); _fails = 0; _steps = 0; Stack.Clear();
            Stack.Push(Run(procedure, caseId));
            Running = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        /// <summary>Several cases one after another ("appendicectomy:SC-7,cholecystectomy:SC-6"); each case's RESULT line goes to <see cref="Summary"/>.</summary>
        public static bool Exam;

        public static void StartMany(string list, bool exam = false)
        {
            Exam = exam;
            Report = ""; Log.Clear(); Stack.Clear(); Summary = "";
            Stack.Push(Many(list));
            Running = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static string Summary { get; private set; } = "";

        private static IEnumerator Many(string list)
        {
            foreach (var item in list.Split(',').Select(s => s.Trim()).Where(s => s.Contains(":")))
            {
                var parts = item.Split(':');
                int before = Log.Length;
                _fails = 0; _steps = 0;
                yield return Exam ? RunExam(parts[0], parts[1]) : Run(parts[0], parts[1]);
                var text = Log.ToString(before, Log.Length - before);
                var result = text.Split('\n').LastOrDefault(l => l.StartsWith("RESULT") || l.StartsWith("could not")) ?? "no result";
                var firstFail = text.Split('\n').FirstOrDefault(l => l.Contains("FAIL") || l.Contains("STUCK")) ?? "";
                Summary += parts[1] + ": " + result.Trim() + (firstFail.Length > 0 ? "  | first problem: " + firstFail.Trim() : "") + "\n";
                var flow = MenuFlow.Current;
                if (flow.Phase != MenuPhase.MainMenu) flow.BackToMenu();
                yield return Frames(5);
            }
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying) { Finish("stopped: not playing"); return; }
            try
            {
                while (Stack.Count > 0)
                {
                    var top = Stack.Peek();
                    if (!top.MoveNext()) { Stack.Pop(); continue; }
                    if (top.Current is IEnumerator nested) { Stack.Push(nested); continue; }
                    return;   // one frame
                }
                Finish("");
            }
            catch (System.Exception e) { Finish("EXCEPTION " + e.GetType().Name + ": " + e.Message); }
        }

        private static void Finish(string why)
        {
            EditorApplication.update -= Tick;
            Running = false;
            if (why.Length > 0) Log.AppendLine(why);
            Report = Log.ToString() + "\nDONE";
            var dir = Path.Combine(Application.dataPath, "../../artifacts/qa");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "clickrun_last.txt"), Report);
        }

        private static bool StartAnyLevel(MenuFlow flow, SessionMode mode, string procedure, string caseId)
        {
            foreach (var level in new[] { TrainingLevel.Beginner, TrainingLevel.Intermediate, TrainingLevel.Advanced })
            {
                if (flow.Phase != MenuPhase.MainMenu) flow.BackToMenu();
                flow.SetLevel(level);
                if (GuidedRun.StartCase(flow, mode, procedure, caseId, 120)) return true;
            }
            return false;
        }

        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        // ------------------------------------------------------------------ the hand

        private static void StandBefore(Vector3 target, float metres)
        {
            var rig = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            var cam = Camera.main.transform;
            var from = Vector3.ProjectOnPlane(cam.position - target, Vector3.up);
            if (from.sqrMagnitude < 1e-4f) from = Vector3.back;
            // a person steps into the room where they can see what they point at: the side they come from first, then round it, never in a doorway or behind a wall
            var loader = Object.FindAnyObjectByType<ProcSense.VR.Boot.RoomLoader>();
            float eye = cam.position.y;
            for (int k = 0; k < 8; k++)
            {
                var dir = Quaternion.Euler(0, (k % 2 == 0 ? 1 : -1) * 45 * ((k + 1) / 2), 0) * from.normalized;
                var spot = new Vector3(target.x, eye, target.z) + dir * metres;
                bool inside = loader == null || loader.InsideSomeRoom(spot);
                bool clear = !Physics.Linecast(spot, target + (spot - target).normalized * .35f, ~0, QueryTriggerInteraction.Ignore);
                bool roomy = !Physics.CheckSphere(spot + Vector3.down * .3f, .25f, ~0, QueryTriggerInteraction.Ignore);
                roomy = roomy && !Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Any(cv => cv.isRootCanvas && cv.enabled && cv.renderMode == RenderMode.WorldSpace && cv.GetComponent<UnityEngine.EventSystems.BaseRaycaster>() != null && cv.GetComponentInParent<ContextPanel>() == null && Vector3.ProjectOnPlane(cv.transform.position - spot, Vector3.up).magnitude < .6f);   // not inside a screen
                roomy = roomy && !Interactable.All.Any(o => o != null && o.isActiveAndEnabled && o.Hitboxes.Any(hb => { var w = o.transform.TransformPoint(hb.center); return Vector3.ProjectOnPlane(w - spot, Vector3.up).magnitude < Mathf.Max(hb.extents.x, hb.extents.z) + .45f && Vector3.ProjectOnPlane(w - target, Vector3.up).magnitude > .3f; }));   // never inside or touching another person or thing
                var right = Vector3.Cross(Vector3.up, (target - spot).normalized).normalized;
                clear = clear && !ScreenBetween(spot, target) && !ScreenBetween(spot + Vector3.down * .15f + right * .2f, target);   // the eye's line and the right hand's
                if (inside && clear && roomy) { from = dir; break; }
            }
            var stand = new Vector3(target.x, 0, target.z) + from.normalized * metres;
            XrPoke.Stand(stand, target - stand);
        }

        /// <summary>True when a lit world screen (the stand, a window) crosses the line from the eye to the target: screens have no colliders, so a linecast misses them, but the hand's ray stops on them.</summary>
        private static bool ScreenBetween(Vector3 eye, Vector3 target)
        {
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!cv.isActiveAndEnabled || cv.renderMode != RenderMode.WorldSpace || cv.GetComponentInParent<ContextPanel>() != null) continue;
                if (cv.GetComponentInChildren<UnityEngine.EventSystems.BaseRaycaster>() == null && cv.GetComponentInParent<UnityEngine.EventSystems.BaseRaycaster>() == null) continue;
                var rt = (RectTransform)cv.transform;
                var plane = new Plane(rt.forward, rt.position);
                var ray = new Ray(eye, target - eye);
                if (!plane.Raycast(ray, out float d) || d > Vector3.Distance(eye, target) - .05f) continue;
                var local = rt.InverseTransformPoint(ray.GetPoint(d));
                if (rt.rect.Contains(new Vector2(local.x, local.y))) return true;
            }
            return false;
        }

        /// <summary>Stands in front of a screen (on the side its text faces), as a trainee reads it.</summary>
        private static void StandBeforeScreen(Transform screen, float metres)
        {
            var rig = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            var front = Vector3.ProjectOnPlane(-screen.forward, Vector3.up).normalized;
            var stand = new Vector3(screen.position.x, 0, screen.position.z) + front * metres;
            XrPoke.Stand(stand, -front);
        }

        /// <summary>Points at a UI element until the ray is on it, then holds and releases the trigger. Sets <see cref="_ok"/>.</summary>
        private static IEnumerator ClickUi(Component element)
        {
            _ok = false;
            if (element == null) yield break;
            var rect = (RectTransform)element.transform;
            var target = XrPoke.Centre(rect);
            for (int i = 0; i < 30; i++)
            {
                XrPoke.Aim(target, false);
                yield return null;
                var hitObject = XrPoke.RayHitObject();   // the object itself: the ward board's rows all have the same name
                if (hitObject != null && (hitObject == element.gameObject || hitObject.transform.IsChildOf(element.transform))) { _ok = true; break; }
            }
            if (!_ok) { Log.AppendLine("     FAIL the ray never reached '" + element.name + "': " + XrPoke.RayHit()); _fails++; yield break; }
            for (int i = 0; i < 3; i++) { XrPoke.Aim(target, true); yield return null; }
            for (int i = 0; i < 3; i++) { XrPoke.Aim(target, false); yield return null; }
            // an action that asks first ("Sign the consent form?"): answer Yes, as a trainee does
            var dialog = ContextPanel.Open != null ? ContextPanel.Open.Confirmation : null;
            if (dialog != null && dialog.gameObject.activeInHierarchy && dialog.Confirm != null && dialog.Confirm.gameObject.activeInHierarchy && element != dialog.Confirm)
            {
                yield return null;
                yield return ClickUi(dialog.Confirm);
            }
        }

        /// <summary>Walks up to a person or thing, points at it and pulls the trigger. Sets <see cref="_ok"/> when its window opened.</summary>
        private static IEnumerator TriggerOn(Interactable who)
        {
            _ok = false;
            if (ContextPanel.Open != null && ContextPanel.Open.Entity == who)
            {
                // still open from before: fine while the trainee stands by it; after walking away they come back and open it again
                if (Vector3.ProjectOnPlane(Camera.main.transform.position - ContextPanel.Open.transform.position, Vector3.up).magnitude < 1.3f) { _ok = true; yield break; }
                ContextPanel.Open.Close();
                yield return null;
            }
            if (ContextPanel.Open != null) ContextPanel.Open.Close();
            InteractableSelector.Bounds(who, out var b);
            var aim = XrPoke.AimPoint(who);
            StandBefore(aim, 1.0f + Mathf.Max(b.extents.x, b.extents.z));
            yield return Frames(2);
            // the first point, then other parts of whom they want (head, chest, legs) when something is in the line (a panel, a folder on the bed, a colleague's shoulder). A person never
            // pulls the trigger while the ray rests on a button: that presses the button (exam SC-6 sent "Read name to patient" that way, 1 Dec 2026).
            var tries = new List<Vector3> { aim };
            foreach (var hb in who.Hitboxes) { var c = who.transform.TransformPoint(hb.center); tries.Add(c + Vector3.up * .3f); tries.Add(c + Vector3.down * .3f); tries.Add(c); }
            tries.Add(aim + Vector3.left * .25f); tries.Add(aim + Vector3.right * .25f);
            string before = "";
            for (int k = 0; k < tries.Count && !_ok; k++)
            {
                var t = tries[k];
                if (ContextPanel.Open != null) { ContextPanel.Open.Close(); yield return null; }
                for (int i = 0; i < (k == 0 ? 6 : 4); i++) { XrPoke.Aim(t, false); yield return null; }
                if (k == 0) before = XrPoke.RayHit();
                if (XrPoke.RayHitObject() != null) continue;   // a button is under the ray: move the hand
                for (int i = 0; i < 3; i++) { XrPoke.Aim(t, true); yield return null; }
                for (int i = 0; i < 3; i++) { XrPoke.Aim(t, false); yield return null; }
                _ok = ContextPanel.Open != null && ContextPanel.Open.Entity == who;
            }
            if (!_ok)
            {
                _fails++;
                Log.AppendLine("     FAIL pulling the trigger on " + who.EntityType + " (" + who.name + ") opened " + (ContextPanel.Open != null ? ContextPanel.Open.Entity.name + "'s window" : "nothing") + " | " + before);
            }
        }

        // ------------------------------------------------------------------ the case

        private static IEnumerator Run(string procedure, string caseId)
        {
            var flow = MenuFlow.Current;
            if (!StartAnyLevel(flow, SessionMode.Practice, procedure, caseId)) { Log.AppendLine("could not start " + caseId); yield break; }
            Log.AppendLine("CLICK RUN (training) " + procedure + " " + caseId);
            yield return Frames(10);   // the case's people and panels are made over the next frames, as in the headset
            float until = Time.realtimeSinceStartup + 6f;               // a person takes a few seconds to look around before the first press (the patient is laid in bed meanwhile)
            while (Time.realtimeSinceStartup < until) yield return null;
            var host = SimulationHost.Instance;
            var tablet = Object.FindAnyObjectByType<ProcSense.VR.Views.TabletView>();
            string lastLine = ""; int repeat = 0, waits = 0;
            for (int guard = 0; guard < 400 && flow.Phase == MenuPhase.Playing; guard++)
            {
                yield return Frames(3);
                var arrow = Object.FindAnyObjectByType<GuidanceArrow>();
                string line = arrow != null ? arrow.Line : "";
                if (line == lastLine) { if (++repeat > 4) { Log.AppendLine("  STUCK on: " + line); _fails++; break; } } else { repeat = 0; Log.AppendLine(_steps + ". " + line); }
                lastLine = line;
                if (line.Contains("every step is done") || line.Length == 0) break;
                if (GuidanceArrow.NextWait)
                {
                    if (GuidanceArrow.NextWaitReason == "ITEM_OUT_OF_ORDER") host.Tick(4);
                    else tablet.PressAction("time_skip", new Dictionary<string, string> { ["minutes"] = "10" });
                    repeat = 0;
                    if (++waits > 40) { Log.AppendLine("  STUCK waiting"); _fails++; break; }
                    continue;
                }
                var place = GuidanceArrow.Place;
                var p = new Dictionary<string, string>(GuidanceArrow.NextActionParams);
                string verb = GuidanceArrow.NextVerb;   // read with the line, before the clock moves on
                int logBefore = host.Session.Log.Entries.Count;
                host.Tick(4);   // a few seconds per press
                if (place.Where == StepPlace.Kind.Entity) yield return AtEntity(place, p);
                else if (place.Where == StepPlace.Kind.Stand) yield return AtStand(tablet, p);
                else if (place.Where == StepPlace.Kind.WardBoard) yield return AtWardBoard(place, verb);
                else { Log.AppendLine("     FAIL nowhere to do " + verb); _fails++; break; }
                yield return Frames(2);
                var entries = host.Session.Log.Entries;
                if (entries.Count == logBefore) { Log.AppendLine("     FAIL nothing was sent"); _fails++; }
                else if (!entries[entries.Count - 1].Accepted) Log.AppendLine("     refused: " + entries[entries.Count - 1].Reject);
                _steps++;
            }
            if (ContextPanel.Open != null) ContextPanel.Open.Close();
            if (flow.Phase == MenuPhase.Playing) { flow.Submit(); flow.Submit(); }
            Log.AppendLine("RESULT: " + (flow.Summary != null ? flow.Summary.Headline : "-") + " | steps " + _steps + ", hand FAILS " + _fails);
        }

        /// <summary>
        /// The examination (QA 1 Dec 2026): no guidance and nothing lit. The trainee knows the case's correct path (the one training teaches) and does each step where it is done:
        /// walks to the person or thing and clicks the button in their window, or clicks the tab and the button on the stand screen, or ticks the ward board; waits when a result or a
        /// colleague is not ready yet.
        /// </summary>
        private static IEnumerator RunExam(string procedure, string caseId)
        {
            var flow = MenuFlow.Current;
            if (!StartAnyLevel(flow, SessionMode.Assessment, procedure, caseId)) { Log.AppendLine("could not start " + caseId + " (exam)"); yield break; }
            Log.AppendLine("CLICK RUN (examination) " + procedure + " " + caseId);
            yield return Frames(10);
            float until = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < until) yield return null;
            var host = SimulationHost.Instance;
            var tablet = Object.FindAnyObjectByType<ProcSense.VR.Views.TabletView>();
            var path = TrainingPaths.Current.For(caseId) ?? new List<PathStep>();
            if (path.Count == 0) Log.AppendLine("  no correct path");
            foreach (var planned in path)
            {
                if (flow.Phase != MenuPhase.Playing) break;
                if (planned.Verb == "wait") { host.Tick(4); continue; }
                var st = TrainingPaths.Resolve(planned, host.Session);
                for (int w = 0; w < 40; w++)   // wait for the clock (a result, a colleague) as a trainee would
                {
                    var check = host.Session.Check(new ProcSense.Core.Actions.SimAction(st.Verb, "patient", ProcSense.Core.Actions.Channel.Vr, new Dictionary<string, string>(st.Params)));
                    if (check.Accepted || (check.Reason != "NOT_READY" && check.Reason != "NOT_GIVEN" && check.Reason != "ITEM_OUT_OF_ORDER")) break;
                    if (check.Reason == "ITEM_OUT_OF_ORDER") host.Tick(4); else tablet.PressAction("time_skip", new Dictionary<string, string> { ["minutes"] = "10" });
                }
                var place = StepPlace.InGame(st.Verb, st.Params);
                int before = host.Session.Log.Entries.Count;
                host.Tick(4);
                _steps++;
                if (place.Where == StepPlace.Kind.Entity)
                {
                    var who = GuidanceArrow.Nearest(place.EntityTypes, Camera.main.transform.position);
                    if (who == null) { Log.AppendLine("     FAIL nobody for " + st.Verb); _fails++; continue; }
                    yield return TriggerOn(who);
                    if (!_ok) continue;
                    var panel = ContextPanel.Open;
                    panel.MoveTo(place.Entry.Id); panel.Redraw();
                    yield return Frames(2);
                    var row = panel.Rows.FirstOrDefault(r => r.Entry.Id == place.Entry.Id);
                    if (row == null) { Log.AppendLine("     FAIL '" + place.Button + "' is not in " + who.EntityType + "'s window"); _fails++; continue; }
                    yield return ClickUi(row.Button);
                    if (_ok && row.Entry.HasForm && ContextPanel.Open != null && ContextPanel.Open.Form != null)
                    {
                        ContextPanel.Open.Form.Set(st.Params);
                        yield return ClickUi(ContextPanel.Open.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Button Form Send"));
                    }
                }
                else if (place.Where == StepPlace.Kind.Stand)
                {
                    if (ContextPanel.Open != null) ContextPanel.Open.Close();
                    StandBeforeScreen(tablet.Canvas.transform, .75f);
                    yield return Frames(3);
                    if (!tablet.TabShown(place.Tab.Id)) { Log.AppendLine("     FAIL the stand screen hides the '" + place.Tab.Label + "' tab needed for '" + place.Button + "'"); _fails++; continue; }
                    yield return ClickUi(tablet.TabButtonFor(place.Tab.Id));
                    yield return Frames(2);
                    var btn = tablet.ShowEntry(place.TabletEntry);
                    yield return Frames(2);
                    yield return ClickUi(btn);
                    yield return Frames(2);
                    if (tablet.FormOpen) { tablet.FillOpenForm(st.Params); yield return ClickUi(tablet.SendButton); }
                }
                else if (place.Where == StepPlace.Kind.WardBoard) yield return AtWardBoard(place, st.Verb);
                else { Log.AppendLine("     FAIL nowhere to do " + st.Verb); _fails++; continue; }
                yield return Frames(2);
                var entries = host.Session.Log.Entries;
                if (entries.Count == before) { Log.AppendLine("     FAIL nothing was sent for " + st.Verb + " at " + place.Where); _fails++; }
                else if (!entries[entries.Count - 1].Accepted) Log.AppendLine("     refused " + st.Verb + ": " + entries[entries.Count - 1].Reject);
            }
            if (ContextPanel.Open != null) ContextPanel.Open.Close();
            if (flow.Phase == MenuPhase.Playing) { flow.Submit(); flow.Submit(); }
            Log.AppendLine("RESULT: " + (flow.Summary != null ? flow.Summary.Headline : "-") + " | steps " + _steps + ", hand FAILS " + _fails);
        }

        private static IEnumerator AtEntity(StepPlace place, Dictionary<string, string> p)
        {
            var who = Object.FindAnyObjectByType<GuidanceArrow>()?.Target ?? GuidanceArrow.Nearest(place.EntityTypes, Camera.main.transform.position);
            if (who == null) { Log.AppendLine("     FAIL nobody to go to"); _fails++; yield break; }
            yield return TriggerOn(who);
            if (!_ok) yield break;
            var panel = ContextPanel.Open;
            yield return Frames(2);
            panel.FollowGuidance();
            var lit = panel.Guided;
            if (lit == null || lit.Entry.Id != place.Entry.Id) { Log.AppendLine("     FAIL the window lit '" + (lit != null ? lit.Entry.Label : "nothing") + "', the line says '" + place.Button + "' | window of " + panel.Entity.name + ", next " + GuidanceArrow.NextEntryId + ", want " + place.Entry.Id + ", form " + (panel.Form != null) + ", rows " + string.Join(",", panel.Rows.Select(r => r.Entry.Id))); _fails++; yield break; }
            yield return ClickUi(lit.Button);
            if (!_ok)
            {
                // a person who cannot reach the button closes the window and opens it again from where they stand
                if (ContextPanel.Open != null) ContextPanel.Open.Close();
                yield return null;
                yield return TriggerOn(who);
                if (!_ok) yield break;
                panel = ContextPanel.Open;
                yield return Frames(2);
                panel.FollowGuidance();
                lit = panel.Guided;
                if (lit == null) yield break;
                _fails--;                                               // the first try is not counted when the second works
                yield return ClickUi(lit.Button);
                if (!_ok) { _fails++; yield break; }
            }
            yield return Frames(2);
            if (lit.Entry.HasForm)
            {
                if (panel == null || panel.Form == null) { Log.AppendLine("     FAIL the form did not open in the window"); _fails++; yield break; }
                panel.Form.Set(p);
                var send = panel.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Button Form Send");
                yield return ClickUi(send);
            }
        }

        private static IEnumerator AtStand(ProcSense.VR.Views.TabletView tablet, Dictionary<string, string> p)
        {
            if (ContextPanel.Open != null) ContextPanel.Open.Close();
            StandBeforeScreen(tablet.Canvas.transform, .75f);
            yield return Frames(3);
            tablet.Guide();
            var tab = tablet.GuidedTabButton; var item = tablet.GuidedButton;
            if (tab == null || item == null) { Log.AppendLine("     FAIL nothing lit on the stand screen"); _fails++; yield break; }
            yield return ClickUi(tab);
            if (!_ok) yield break;
            yield return Frames(2);
            yield return ClickUi(item);
            if (!_ok) yield break;
            yield return Frames(2);
            if (tablet.FormOpen)
            {
                tablet.FillOpenForm(p);
                yield return ClickUi(tablet.SendButton);
            }
        }

        private static IEnumerator AtWardBoard(StepPlace place, string verb)
        {
            if (ContextPanel.Open != null) ContextPanel.Open.Close();
            var board = Object.FindAnyObjectByType<ProcSense.VR.UI.Checklist.WardChecklistPanel>();
            if (board == null) { Log.AppendLine("     FAIL no ward board"); _fails++; yield break; }
            StandBeforeScreen(board.Canvas.transform, .9f);
            yield return Frames(3);
            string want = System.Text.RegularExpressions.Regex.Replace(place.Button, @"^\s*Tick:\s*", "").Trim();
            var button = board.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.gameObject.activeInHierarchy &&
                         (b.GetComponentInChildren<TMPro.TMP_Text>(true)?.text ?? "").IndexOf(want.Length > 20 ? want.Substring(0, 20) : want, System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (verb == "sign_ward_checklist") button = board.GetComponentsInChildren<Button>(true).LastOrDefault(b => b.gameObject.activeInHierarchy);
            if (button == null) { Log.AppendLine("     FAIL no board button for '" + want + "'"); _fails++; yield break; }
            int before = SimulationHost.Instance.Session.Log.Entries.Count;
            yield return ClickUi(button);
            yield return Frames(2);
            if (SimulationHost.Instance.Session.Log.Entries.Count == before)
                Log.AppendLine("     board: aimed '" + (button.GetComponentInChildren<TMPro.TMP_Text>(true)?.text ?? "").Replace("\n", " ") + "' hit " + (XrPoke.RayHitObject() != null ? XrPoke.RayHitObject().name : "nothing") + " clickOk " + _ok + " hint '" + board.HintText + "' t " + Time.unscaledTime.ToString("F2"));
        }
    }
}
