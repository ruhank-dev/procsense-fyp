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
