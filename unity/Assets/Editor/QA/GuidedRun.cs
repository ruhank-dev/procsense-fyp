using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ProcSense.Core;
using ProcSense.Core.Actions;
using ProcSense.Core.Content;
using ProcSense.VR.Bridge;
using ProcSense.VR.Flow;
using ProcSense.VR.Interaction;
using ProcSense.VR.UI.Training;
using UnityEngine;

namespace ProcSense.EditorTools.QA
{
    /// <summary>
    /// Scenario QA in Play mode (Quest test of 27 Nov 2026): plays a whole case the way a trainee would and writes what they saw.
    /// Training: it does only what the guidance line names. A form is filled with the values of the case's recorded correct run (tests/golden), the stand-in for the
    /// trainee's own clinical choice. When the line names no single button it is logged as a GUIDANCE GAP and the next action of the correct run is taken instead.
    /// Examination: the recorded correct run is played through the gateway, then the patient is submitted. The report goes to artifacts/qa/.
    /// </summary>
    public static class GuidedRun
    {
        private static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));

        private sealed class Golden { public string Verb; public double T; public Dictionary<string, string> Params = new Dictionary<string, string>(); public bool Used; }

        /// <summary>Seconds of simulated time between two presses (a trainee takes a few seconds; colleagues answer their own checklist items on the clock).</summary>
        public const double PressSeconds = 4.0;

        private static List<Golden> LoadGolden(string caseId)
        {
            var path = Path.Combine(Root, "tests/golden/" + caseId + "_correct.actions.json");
            var list = new List<Golden>();
            if (!File.Exists(path)) return list;
            foreach (Dictionary<string, object> a in (List<object>)MiniJson.Parse(File.ReadAllText(path)))
            {
                var g = new Golden { Verb = (string)a["verb"], T = a.TryGetValue("t", out var t) ? Convert.ToDouble(t, CultureInfo.InvariantCulture) : 0 };
                if (a.TryGetValue("params", out var p) && p is Dictionary<string, object> map)
                    foreach (var kv in map) g.Params[kv.Key] = Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                list.Add(g);
            }
            return list;
        }

        /// <summary>Draws cases until <paramref name="caseId"/> comes up (the menu draws at random); returns false if it never does.</summary>
        public static bool StartCase(MenuFlow flow, SessionMode mode, string procedure, string caseId, int tries = 60)
        {
            for (int i = 0; i < tries; i++)
            {
                if (flow.Phase != MenuPhase.MainMenu) flow.BackToMenu();
                flow.ChooseMode(mode);
                if (!flow.ChooseSurgery(procedure, flow.Level)) continue;
                if (flow.Plan.CaseId != caseId) continue;
                return flow.Begin();
            }
            return false;
        }

        private static ActionOutcome Do(SimulationHost host, string verb, Dictionary<string, string> p) =>
            ActionGateway.Apply(host, new SimAction(verb, "patient", Channel.Vr, p), ActionSource.Menu);

        private static void MarkUsed(List<Golden> golden, string verb, Dictionary<string, string> p)
        {
            var g = golden.FirstOrDefault(x => !x.Used && x.Verb == verb && x.Params.All(kv => p.TryGetValue(kv.Key, out var v) && v == kv.Value))
                    ?? golden.FirstOrDefault(x => !x.Used && x.Verb == verb);
            if (g != null) g.Used = true;
        }

        public static string Training(string procedure, string caseId, int maxSteps = 250)
        {
            var flow = MenuFlow.Current;
            var sb = new StringBuilder("TRAINING " + procedure + " " + caseId + "\n");
            if (!StartCase(flow, SessionMode.Practice, procedure, caseId)) return sb.Append("could not start the case\n").ToString();
            var host = SimulationHost.Instance;
            var golden = LoadGolden(caseId);
            var cat = InteractionCatalogue.Current;
            var arrow = UnityEngine.Object.FindAnyObjectByType<GuidanceArrow>();
            var gp = GuidedPractice.Instance;
            var panel = UnityEngine.Object.FindAnyObjectByType<FlowPanel>();
            string lastLine = "", lastMsg = gp.LastMessage; int repeat = 0, gaps = 0, refused = 0, corrected = 0, steps = 0, waits = 0;
            for (; steps < maxSteps && flow.Phase == MenuPhase.Playing; steps++)
            {
                gp.Settle();
                if (gp.LastMessage != lastMsg) { corrected++; sb.AppendLine("     !! correction: " + gp.LastMessage.Replace("\n", " / ")); lastMsg = gp.LastMessage; }
                arrow.Step(Time.unscaledTime);
                string line = arrow.Line, id = GuidanceArrow.NextEntryId;
                if (line == lastLine) { if (++repeat >= 6) { sb.AppendLine("  STUCK on: " + line); break; } } else repeat = 0;
                if (string.IsNullOrEmpty(id) && GuidanceArrow.PathCount > 0 && line.Contains("everything is done"))
                {
                    sb.AppendLine(steps + ". " + line);
                    break;
                }
                if (string.IsNullOrEmpty(gp.Current) && GuidanceArrow.PathCount == 0)
                {
                    sb.AppendLine(steps + ". [all goals done] panel: " + panel.NextStepText().Replace("\n", " | "));
                    break;
                }
                if (line != lastLine) sb.AppendLine(steps + ". [" + gp.Current + "] " + line);
                lastLine = line;

                if (GuidanceArrow.NextWait)
                {
                    bool colleague = GuidanceArrow.NextWaitReason == "ITEM_OUT_OF_ORDER";
                    if (colleague) { sb.AppendLine("     -> waited (a colleague answers first), as the line says"); host.Tick(PressSeconds); }
                    else
                    {
                        // the line says: open the tablet and choose "Let time pass" (one tick of the host only moves the clock a little)
                        var skip = Do(host, "time_skip", new Dictionary<string, string> { { "minutes", "10" } });
                        sb.AppendLine("     -> pressed “Let time pass” (10 minutes) as the line says (" + GuidanceArrow.NextWaitReason + ")" + (skip.Accepted ? "" : "  REFUSED " + skip.RejectReason));
                    }
                    repeat = 0;
                    if (++waits > 30) { sb.AppendLine("  STUCK waiting"); break; }
                    continue;
                }
                string verb; var p = new Dictionary<string, string>(); string how;
                if (!string.IsNullOrEmpty(id) && cat.Entries.TryGetValue(id, out var e))
                {
                    verb = e.Verb; foreach (var kv in e.Params) p[kv.Key] = kv.Value; how = "pressed “" + e.Label + "”";
                    if (GuidanceArrow.NextParams.Count > 0)
                    {
                        foreach (var kv in GuidanceArrow.NextParams) p[kv.Key] = kv.Value;
                        if (e.HasForm) how += " + form as the line says";
                    }
                    else if (e.HasForm)
                    {
                        var g = golden.FirstOrDefault(x => !x.Used && x.Verb == verb && e.Params.All(kv => x.Params.TryGetValue(kv.Key, out var v) && v == kv.Value));
                        if (g != null) { foreach (var kv in g.Params) p[kv.Key] = kv.Value; how += " + form " + string.Join(", ", g.Params.Select(kv => kv.Key + "=" + kv.Value)); }
                        else how += " + form (no recorded value)";
                    }
                }
                else
                {
                    var g = golden.FirstOrDefault(x => !x.Used);
                    if (g == null) { sb.AppendLine("  GUIDANCE GAP and the recorded run is used up"); break; }
                    gaps++;
                    verb = g.Verb; foreach (var kv in g.Params) p[kv.Key] = kv.Value;
                    how = "GUIDANCE GAP: did " + verb + (p.Count > 0 ? "(" + string.Join(", ", p.Select(kv => kv.Key + "=" + kv.Value)) + ")" : "") + " from the correct run";
                }
                host.Tick(PressSeconds);   // the trainee takes a few seconds per press
                var o = Do(host, verb, p);
                MarkUsed(golden, verb, p);
                if (!o.Accepted) refused++;
                sb.AppendLine("     -> " + how + (o.Accepted ? "" : "  REFUSED " + o.RejectReason));
            }
            sb.AppendLine("board: " + panel.NextStepText().Replace("\n", " | "));
            sb.AppendLine("goals: " + string.Join(" ", host.Observable.Goals.Select(g => g.Id + ":" + g.State)));
            if (flow.Phase == MenuPhase.Playing) { flow.Submit(); var s = flow.Submit(); sb.AppendLine("submit: " + (s.Accepted ? "accepted" : "refused " + s.RejectReason)); }
            sb.AppendLine("RESULT: " + (flow.Summary != null ? flow.Summary.Headline : "-") + "  | steps " + steps + ", guidance gaps " + gaps + ", refused " + refused + ", corrections " + corrected);
            sb.AppendLine("results panel: " + panel.BodyText.Replace("\n", " | "));
            Write("training_" + caseId, sb.ToString());
            return sb.ToString();
        }

        /// <summary>
        /// Quest test 29 Nov 2026: a first-time trainee who uses only the stand screen. Training: each step is what the guidance line says, made on the stand screen the way a trainee does it
        /// (the lit button, or its form filled as the line says). At every step it checks that the line, the lit tab and button, the hint and the training board name the same step, and writes any
        /// disagreement as MISMATCH. Examination (no guidance): the recorded correct run, every action made on the stand screen; an action the screen cannot make is NOT ON THE STAND.
        /// </summary>
        public static string Stand(string procedure, string caseId, SessionMode mode, int maxSteps = 300)
        {
            var flow = MenuFlow.Current;
            var sb = new StringBuilder((mode == SessionMode.Practice ? "STAND TRAINING " : "STAND EXAMINATION ") + procedure + " " + caseId + "\n");
            if (!StartCase(flow, mode, procedure, caseId)) return sb.Append("could not start the case\n").ToString();
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) InteractableBinder.BindScene(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i));   // the people a case places, as the next frame marks them
            InteractableBinder.BindRuntime();
            foreach (var st in UnityEngine.Object.FindObjectsByType<ProcSense.VR.UI.ClinicalPanelStation>(FindObjectsSortMode.None)) st.Sync();   // the ward board of this case, as its next frame makes it
            var host = SimulationHost.Instance;
            var tablet = UnityEngine.Object.FindAnyObjectByType<ProcSense.VR.Views.TabletView>();
            var arrow = UnityEngine.Object.FindAnyObjectByType<GuidanceArrow>();
            var board = UnityEngine.Object.FindAnyObjectByType<TrainingBoardView>();
            var panel = UnityEngine.Object.FindAnyObjectByType<FlowPanel>();
            var gp = GuidedPractice.Instance;
            int refused = 0, mismatches = 0, steps = 0, waits = 0, missing = 0, repeat = 0, corrected = 0;
            string lastLine = "", lastMsg = gp != null ? gp.LastMessage : "";
            void Mismatch(string what) { mismatches++; sb.AppendLine("     MISMATCH " + what); }
            var places = new Dictionary<string, int>();
            // where the trainee does it (Quest test 29 Nov 2026, second round): the stand screen for its own work, the window of the person or thing that carries it, the ward checklist board
            bool Press(string verb, Dictionary<string, string> p, out string reason)
            {
                int before = host.Session.Log.Entries.Count;
                var place = StepPlace.InGame(verb, p);
                string key = place.Where == StepPlace.Kind.Entity ? place.EntityTypes[0] : place.Where.ToString();
                places[key] = places.TryGetValue(key, out var n) ? n + 1 : 1;
                bool made;
                reason = "";
                if (place.Where == StepPlace.Kind.Entity)
                {
                    var head = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
                    var who = GuidanceArrow.Nearest(place.EntityTypes, head);
                    if (who == null) { reason = "NOBODY TO DO IT"; return false; }
                    if (ContextPanel.Open == null || ContextPanel.Open.Entity != who) ContextPanel.Toggle(who);
                    made = ContextPanel.Open != null && ContextPanel.Open.PressAction(verb, p) != null;
                    if (!made) { reason = "NOT IN " + who.EntityType.ToUpperInvariant() + "'S WINDOW"; return false; }
                }
                else if (place.Where == StepPlace.Kind.WardBoard)
                {
                    var wb = UnityEngine.Object.FindAnyObjectByType<ProcSense.VR.UI.Checklist.WardChecklistPanel>();
                    if (wb == null) { reason = "NO WARD BOARD"; return false; }
                    if (verb == "sign_ward_checklist") wb.Sign(); else wb.Verify(p.TryGetValue("item", out var it) ? it : "");
                    made = true;
                }
                else made = tablet.PressAction(verb, p);
                if (!made) { reason = "NOT ON THE STAND"; return false; }
                var entries = host.Session.Log.Entries;
                if (entries.Count == before) { reason = "nothing sent"; return false; }
                var e = entries[entries.Count - 1];
                reason = e.Accepted ? "" : e.Reject;
                return e.Accepted;
            }
            if (mode == SessionMode.Practice)
            {
                for (; steps < maxSteps && flow.Phase == MenuPhase.Playing; steps++)
                {
                    if (gp != null) { gp.Settle(); if (gp.LastMessage != lastMsg) { corrected++; sb.AppendLine("     !! correction: " + gp.LastMessage.Replace("\n", " / ")); lastMsg = gp.LastMessage; } }
                    arrow.Step(Time.unscaledTime);
                    tablet.Guide();
                    if (board != null) board.Refresh();
                    string line = arrow.Line;
                    if (line == lastLine) { if (++repeat >= 6) { sb.AppendLine("  STUCK on: " + line); break; } } else repeat = 0;
                    if (line != lastLine) sb.AppendLine(steps + ". " + line);
                    lastLine = line;
                    if (line.Contains("every step is done") || (GuidanceArrow.PathCount == 0 && GuidanceArrow.NextVerb.Length == 0)) break;
                    // the other places a trainee looks must name the same step
                    string hint = GuidanceArrow.Explain();
                    if (!hint.Contains(GuidanceArrow.StepText.Length > 1 ? GuidanceArrow.StepText.Substring(1) : "")) Mismatch("hint: " + hint);
                    if (line.Contains("“") && GuidanceArrow.StandButton.Length == 0) Mismatch("no button named for: " + GuidanceArrow.NextVerb);
                    if (!GuidanceArrow.NextWait && GuidanceArrow.Place.Where == StepPlace.Kind.Entity)
                    {
                        // walk up and pull the trigger: the window must open with the named button lit
                        var who = GuidanceArrow.Nearest(GuidanceArrow.Place.EntityTypes, Camera.main != null ? Camera.main.transform.position : Vector3.zero);
                        if (who == null) Mismatch("nobody to go to for " + GuidanceArrow.NextVerb);
                        else
                        {
                            if (ContextPanel.Open == null || ContextPanel.Open.Entity != who) ContextPanel.Toggle(who); else ContextPanel.Open.FollowGuidance();   // what its Update does every frame
                            var lit = ContextPanel.Open != null ? ContextPanel.Open.Guided : null;
                            if (lit == null || lit.Entry.Id != GuidanceArrow.Place.Entry.Id) Mismatch("window of " + who.EntityType + " lit '" + (lit != null ? lit.Entry.Label : "(none)") + "' but the line says '" + GuidanceArrow.StandButton + "'");
                            if (!line.Contains("“" + GuidanceArrow.StandButton + "”")) Mismatch("the line does not name the window's button");
                        }
                    }
                    if (!GuidanceArrow.NextWait && GuidanceArrow.NextAtStand)
                    {
                        if (ContextPanel.Open != null) ContextPanel.Open.Close();
                        var lit = tablet.GuidedButton;
                        string litLabel = lit != null ? lit.GetComponentInChildren<TMPro.TMP_Text>(true).text : "(none)";
                        if (lit == null || !litLabel.StartsWith(GuidanceArrow.StandButton)) Mismatch("lit button '" + litLabel + "' but the line says '" + GuidanceArrow.StandButton + "'");
                    }
                    if (board != null && GuidanceArrow.PathCount > 0 && board.Model.ObjectiveId != "path." + (GuidanceArrow.PathIndex - 1)) Mismatch("board is at " + board.Model.ObjectiveId + ", the line at step " + GuidanceArrow.PathIndex);
                    if (GuidanceArrow.NextWait)
                    {
                        if (GuidanceArrow.NextWaitReason == "ITEM_OUT_OF_ORDER") { host.Tick(PressSeconds); sb.AppendLine("     -> waited (a colleague answers first)"); }
                        else { bool ok = Press("time_skip", new Dictionary<string, string> { { "minutes", "10" } }, out var r); sb.AppendLine("     -> “Let time pass” 10 minutes on the stand" + (ok ? "" : "  REFUSED " + r)); }
                        repeat = 0;
                        if (++waits > 30) { sb.AppendLine("  STUCK waiting"); break; }
                        continue;
                    }
                    if (GuidanceArrow.NextVerb.Length == 0) { sb.AppendLine("  GUIDANCE GAP: the line names no action"); break; }
                    host.Tick(PressSeconds);
                    var p = new Dictionary<string, string>(GuidanceArrow.NextActionParams);
                    if (!Press(GuidanceArrow.NextVerb, p, out var why)) { refused++; if (why == "NOT ON THE STAND") missing++; sb.AppendLine("     -> " + GuidanceArrow.StandTab + " / " + GuidanceArrow.StandButton + "  REFUSED " + why); }
                }
            }
            else
            {
                // no guidance on screen: the trainee knows the case's correct path (the same one training teaches) and makes every action on the stand screen, waiting when a result
                // is not back or a colleague is answering, as they would
                var path = TrainingPaths.Current.For(caseId) ?? new List<PathStep>();
                if (path.Count == 0) sb.AppendLine("  no correct path for this case");
                foreach (var planned in path)
                {
                    if (planned.Verb == ExamControl.SubmitPatient) break;
                    var st = TrainingPaths.Resolve(planned, host.Session);
                    host.Tick(PressSeconds);
                    steps++;
                    string why = "";
                    bool ok = false;
                    for (int tries = 0; tries < 40; tries++)   // wait (without pressing) while the step is only waiting for the clock: pressing early is a skipped checklist item
                    {
                        var check = host.Session.Check(new SimAction(st.Verb, "patient", Channel.Vr, new Dictionary<string, string>(st.Params)));
                        if (check.Accepted || (check.Reason != "NOT_READY" && check.Reason != "NOT_GIVEN" && check.Reason != "ITEM_OUT_OF_ORDER")) break;
                        if (check.Reason == "ITEM_OUT_OF_ORDER") host.Tick(PressSeconds);
                        else Press("time_skip", new Dictionary<string, string> { { "minutes", "10" } }, out _);
                    }
                    ok = Press(st.Verb, st.Params, out why);
                    if (!ok) { refused++; if (why == "NOT ON THE STAND") missing++; sb.AppendLine("  " + st.Verb + "(" + string.Join(",", st.Params.Select(kv => kv.Key + "=" + kv.Value)) + ") " + why); }
                }
                arrow.Step(Time.unscaledTime); tablet.Guide(); if (board != null) board.Refresh();   // one frame of the views, as the game draws them
                if (GuidanceArrow.PathCount > 0 || GuidanceArrow.NextVerb.Length > 0 || arrow.Line.Length > 0) Mismatch("guidance shown in the examination");
                var boardCanvas = board != null ? board.Canvas : null;
                if (boardCanvas != null && boardCanvas.gameObject.activeSelf) Mismatch("training board shown in the examination");
                if (tablet.GuidedButton != null) Mismatch("a lit button in the examination");
            }
            if (flow.Phase == MenuPhase.Playing) { flow.Submit(); var s = flow.Submit(); sb.AppendLine("submit: " + (s.Accepted ? "accepted" : "refused " + s.RejectReason)); }
            if (ContextPanel.Open != null) ContextPanel.Open.Close();
            sb.AppendLine("places: " + string.Join(", ", places.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " " + kv.Value)));
            sb.AppendLine("RESULT: " + (flow.Summary != null ? flow.Summary.Headline : "-") + (flow.Summary?.Grade != null ? "  score " + flow.Summary.Grade.Score100 : "")
                          + "  | steps " + steps + ", refused " + refused + ", not on the stand " + missing + ", mismatches " + mismatches + ", corrections " + corrected);
            Write((mode == SessionMode.Practice ? "stand_training_" : "stand_exam_") + caseId, sb.ToString());
            return sb.ToString();
        }

        /// <summary>Every case of the catalogue through <see cref="Stand"/> (the examination: only the cases approved for it), each at the first level that draws it; a one-line summary per case.</summary>
        public static string StandAll(SessionMode mode, string only = "")
        {
            var flow = MenuFlow.Current;
            var cat = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Path.Combine(Root, "content/ui/case_catalogue.json")));
            var sb = new StringBuilder();
            foreach (Dictionary<string, object> c in (List<object>)cat["cases"])
            {
                string id = (string)c["id"], procedure = (string)c["procedure"], status = (string)c["status"];
                if (only.Length > 0 && !only.Split(',').Any(o => o == id || (o.EndsWith("*") && id.StartsWith(o.TrimEnd('*'))))) continue;   // ids, or a prefix ending in *
                if (mode == SessionMode.Assessment && status != "APPROVED_FOR_ASSESSMENT") { sb.AppendLine(id + ": not approved for the examination (" + status + ")"); continue; }
                string report = null;
                foreach (var level in new[] { TrainingLevel.Beginner, TrainingLevel.Intermediate, TrainingLevel.Advanced })
                {
                    if (flow.Phase != MenuPhase.MainMenu) flow.BackToMenu();
                    flow.SetLevel(level);
                    try { report = Stand(procedure, id, mode); }
                    catch (Exception e) { report = "EXCEPTION " + e.GetType().Name + ": " + e.Message + "\nRESULT: -"; }
                    if (!report.Contains("could not start")) { report = report.Replace("\nRESULT:", "\nRESULT (" + level + "):"); break; }
                }
                var result = report.Split('\n').LastOrDefault(l => l.StartsWith("RESULT")) ?? report.Split('\n').Last(l => l.Length > 0);
                sb.AppendLine(id + ": " + result.Trim());
            }
            if (flow.Phase != MenuPhase.MainMenu) flow.BackToMenu();
            flow.SetLevel(TrainingLevel.Beginner);
            Write((mode == SessionMode.Practice ? "stand_training" : "stand_exam") + "_ALL" + (only.Length > 0 && only.Length < 20 ? "_" + only.Replace("*", "").Replace(",", "_") : ""), sb.ToString());
            return sb.ToString();
        }

        public static string Examination(string procedure, string caseId) => Replay(procedure, caseId, SessionMode.Assessment);

        /// <summary>Plays the case's recorded correct run through the gateway in the given mode, then submits.</summary>
        public static string Replay(string procedure, string caseId, SessionMode mode)
        {
            var flow = MenuFlow.Current;
            var sb = new StringBuilder((mode == SessionMode.Assessment ? "EXAMINATION " : "REPLAY (practice) ") + procedure + " " + caseId + "\n");
            if (!StartCase(flow, mode, procedure, caseId)) return sb.Append("could not start the case (not approved for this mode?)\n").ToString();
            var host = SimulationHost.Instance;
            var panel = UnityEngine.Object.FindAnyObjectByType<FlowPanel>();
            var arrow = UnityEngine.Object.FindAnyObjectByType<GuidanceArrow>();
            arrow.Step(Time.unscaledTime);
            sb.AppendLine("panel: " + panel.NextStepText() + " | arrow shown: " + arrow.ArrowShown + " | line: '" + arrow.Line + "'");
            int refused = 0; double clock = 0;
            foreach (var g in LoadGolden(caseId))
            {
                if (g.Verb == ExamControl.SubmitPatient) break;
                if (g.T > clock) { host.Tick(g.T - clock); clock = g.T; }   // the recorded run's own timing
                var o = Do(host, g.Verb, g.Params);
                if (!o.Accepted) { refused++; sb.AppendLine("  refused " + g.Verb + "(" + string.Join(",", g.Params.Select(kv => kv.Key + "=" + kv.Value)) + ") " + o.RejectReason); }
            }
            flow.Submit(); var s = flow.Submit();
            sb.AppendLine("submit: " + (s.Accepted ? "accepted" : "refused " + s.RejectReason) + ", refused actions " + refused);
            sb.AppendLine("RESULT: " + (flow.Summary != null ? flow.Summary.Headline : "-"));
            sb.AppendLine("results panel: " + panel.BodyText.Replace("\n", " | "));
            Write((mode == SessionMode.Assessment ? "exam_" : "replay_") + caseId, sb.ToString());
            return sb.ToString();
        }

        private static void Write(string name, string text)
        {
            var dir = Path.Combine(Root, "artifacts/qa");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, name + ".txt"), text);
        }
    }
}
