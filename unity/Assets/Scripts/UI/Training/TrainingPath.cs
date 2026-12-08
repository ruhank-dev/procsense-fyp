using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.Core.Content;
using ProcSense.Core.Logging;
using ProcSense.VR.Interaction;

namespace ProcSense.VR.UI.Training
{
    /// <summary>One action of a case's correct path: the verb and its parameters.</summary>
    public sealed class PathStep
    {
        public string Verb = "";
        public Dictionary<string, string> Params = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// The whole correct path of a case (content/ui/training_paths.json, built from the reviewed correct runs), so training guides a trainee through every step to the theatre door one
    /// button at a time (Quest test of 27 Nov 2026). It only says which button comes next; the engine still accepts, refuses and scores every action.
    /// </summary>
    public sealed class TrainingPaths
    {
        public const string File = "ui/training_paths.json";
        public readonly Dictionary<string, List<PathStep>> Cases = new Dictionary<string, List<PathStep>>(StringComparer.Ordinal);

        public static TrainingPaths Parse(string json)
        {
            var paths = new TrainingPaths();
            if (string.IsNullOrEmpty(json) || !(MiniJson.Parse(json) is Dictionary<string, object> root) || !(root.TryGetValue("cases", out var c) && c is Dictionary<string, object> cases)) return paths;
            foreach (var kv in cases) paths.Cases[kv.Key] = Steps(kv.Value);
            return paths;
        }

        private static List<PathStep> Steps(object value)
        {
            var list = new List<PathStep>();
            if (value is List<object> steps)
                foreach (var s in steps.OfType<Dictionary<string, object>>())
                {
                    var step = new PathStep { Verb = s.TryGetValue("verb", out var v) ? v as string ?? "" : "" };
                    if (s.TryGetValue("params", out var p) && p is Dictionary<string, object> map)
                        foreach (var pv in map) step.Params[pv.Key] = Convert.ToString(pv.Value, System.Globalization.CultureInfo.InvariantCulture);
                    list.Add(step);
                }
            return list;
        }

        /// <summary>The step list of a generated case, taken from its package ("training_path"). A null package, or one without a list, removes any earlier list under the same case id.</summary>
        public void Register(string caseId, string packageJson)
        {
            Cases.Remove(caseId);
            _completed.Remove(caseId);
            if (packageJson != null && MiniJson.Parse(packageJson) is Dictionary<string, object> root && root.TryGetValue("training_path", out var steps)) Cases[caseId] = Steps(steps);
        }

        private static TrainingPaths _current;
        public static TrainingPaths Current
        {
            get
            {
                if (_current != null) return _current;
                try { _current = Parse(ProcSense.VR.Content.UnityContentReader.ForThisPlatform().ReadText(File)); }
                catch (Exception) { _current = new TrainingPaths(); }
                return _current;
            }
        }

        private static Dictionary<string, string> _labels;

        /// <summary>The words the tablet's forms show for an option value (content/ui/tablet.json): "TR-ABX-S2" is "Broad antibiotics (emergency appendicitis)". Null when the forms do not name it.</summary>
        public static string OptionLabel(string value)
        {
            if (_labels == null)
            {
                _labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try { Collect(MiniJson.Parse(ProcSense.VR.Content.UnityContentReader.ForThisPlatform().ReadText("ui/tablet.json"))); } catch (Exception) { }
            }
            return value != null && _labels.TryGetValue(value, out var l) ? l : null;
        }

        private static void Collect(object node)
        {
            if (node is Dictionary<string, object> map)
            {
                if (map.TryGetValue("value", out var v) && v is string value && map.TryGetValue("label", out var l) && l is string label && !_labels.ContainsKey(value)) _labels[value] = label;
                foreach (var child in map.Values) Collect(child);
            }
            else if (node is List<object> list) foreach (var child in list) Collect(child);
        }

        private static string Say(string value, Func<string, string> name = null) => OptionLabel(value) ?? name?.Invoke(value) ?? TrainingBoardText.Words(value);

        public List<PathStep> For(string caseId)
        {
            if (caseId == null || !Cases.TryGetValue(caseId, out var p)) return null;
            if (_completed.TryGetValue(caseId, out var done)) return done;
            var host = ProcSense.VR.Bridge.SimulationHost.Instance;
            var s = host != null ? host.Session : null;
            if (s == null || s.Case.Id != caseId || host.Content == null) return p;
            var tables = host.Content.Investigations;
            var full = WithNeededTests(p, s.NeededTests, id => tables.Find(id));
            _completed[caseId] = full;
            return full;
        }

        private readonly Dictionary<string, List<PathStep>> _completed = new Dictionary<string, List<PathStep>>(StringComparer.Ordinal);

        /// <summary>The WHO Time Out item "Is essential imaging displayed?".</summary>
        public const string ImagingItem = "time_out.07";

        /// <summary>A response worked out from the session when the step comes: "yes" when an imaging report has been viewed, else "na" (the checklist's own rule).</summary>
        public const string ImagingAnswer = "=imaging";

        /// <summary>The step with any answer that depends on the session worked out now; the same step when there is none.</summary>
        public static PathStep Resolve(PathStep step, ProcSense.Core.Session s)
        {
            if (step == null || !step.Params.ContainsValue(ImagingAnswer)) return step;
            bool shown = s != null && s.Patient.Clinical.Investigations.Any(x => x.Kind == "imaging" && x.Report != null && (x.State == "VIEWED" || x.State == "ACKNOWLEDGED"));
            var now = new PathStep { Verb = step.Verb };
            foreach (var kv in step.Params) now.Params[kv.Key] = kv.Value == ImagingAnswer ? (shown ? "yes" : "na") : kv.Value;
            return now;
        }

        /// <summary>Why the last <see cref="Urgent"/> step is needed, in words ("the heart rate is over 130").</summary>
        public static string UrgentWhy { get; private set; } = "";

        /// <summary>Simulated seconds left to answer the last <see cref="Urgent"/> step.</summary>
        public static double UrgentSecondsLeft { get; private set; }

        /// <summary>
        /// The response an event happening now still expects, as a step, the nearest deadline first; null when nothing is owed. Training leads with it before the recorded path (QA 1 Dec 2026:
        /// in SC-29 the heart rate passed 130 during "Let time pass" and the guidance went on waiting for results until the five minutes to call the senior were gone). A call to the senior
        /// gets its SBAR words from the event. The engine still decides whether it counts.
        /// </summary>
        public static PathStep Urgent(ProcSense.Core.Session s, List<PathStep> path = null)
        {
            var pending = s?.Director?.Pending();
            if (pending == null || pending.Count == 0) { UrgentWhy = ""; return null; }
            var p = pending[0];
            UrgentWhy = EventWords(p.Event);
            // the path's own call still to come answers it as well (SC-29 calls the senior about the fever a few steps on): bring that one forward instead of a second call
            // (only a near one: a call further on is about something else, such as SC-29's call about consent)
            UrgentSecondsLeft = (p.DeadlineStep - s.Clock.Steps) * ProcSense.Core.Time.SimClock.Step;
            var ahead = Remaining(path, s.Log.Entries).Take(3).FirstOrDefault(x => x.Verb == p.Response.Verb && p.Response.Params.All(kv => x.Params.TryGetValue(kv.Key, out var v) && string.Equals(v, kv.Value, StringComparison.OrdinalIgnoreCase)));
            if (ahead != null) return ahead;
            var step = new PathStep { Verb = p.Response.Verb };
            foreach (var kv in p.Response.Params) step.Params[kv.Key] = kv.Value;
            if (step.Verb == "escalate")
            {
                if (!step.Params.ContainsKey("role")) step.Params["role"] = "senior";
                if (!step.Params.ContainsKey("s")) step.Params["s"] = "the patient has changed: " + UrgentWhy;
                if (!step.Params.ContainsKey("b")) step.Params["b"] = "seen on the monitor and observations just now";
                if (!step.Params.ContainsKey("a")) step.Params["a"] = "the patient may be deteriorating";
                if (!step.Params.ContainsKey("r")) step.Params["r"] = "please come and review the patient now";
            }
            return step;
        }

        private static string EventWords(string id)
        {
            switch (id)
            {
                case "E-HIGH-HR": return "the heart rate is over 130";
                case "E-LOW-HR": return "the heart rate is 40 or less";
                case "E-LOW-BP": return "the systolic blood pressure is 90 or less";
                case "E-LOW-OXYGEN": return "the oxygen saturation is 91% or less";
                case "E-FAST-BREATHING": return "the breathing rate is 25 or more";
                case "E-SLOW-BREATHING": return "the breathing rate is 8 or less";
                case "E-FEVER": return "the temperature is 38 C or more";
                case "E-COLD": return "the temperature is 36 C or less";
                case "E-PAIN-WORSE": return "the pain is 9 out of 10 despite pain relief";
                case "E-HYPERSENSITIVITY": return "the patient is having an allergic reaction";
                case "E-TEST-DECLINED": return "the patient declined the test";
                default: return TrainingBoardText.Words((id.StartsWith("E-") ? id.Substring(2) : id).ToLowerInvariant().Replace('-', '_'));
            }
        }

        /// <summary>The trip to the scanner used for a scan the recorded path did not order, when the path orders no other scan to copy it from.</summary>
        public static readonly Dictionary<string, string> DefaultScanTrip = new Dictionary<string, string>
        {
            ["mode"] = "trolley", ["escort"] = "porter,nurse", ["monitoring"] = "portable", ["oxygen"] = "false", ["accompany"] = "false",
        };

        /// <summary>
        /// Quest test 29 Nov 2026: a trainee who did every guided step still did not pass (SC-7: 77, SC-3: 85). The recorded paths leave out some of the tests the engine counts as needed for the
        /// case (SC-7 orders the chest X-ray but not the blood count, CRP, kidney tests and urine dipstick), so the goals "tests ordered" and "results reviewed" were missed. A path that goes on to
        /// the readiness decision gets every needed test it lacks: ordered with the others (a blood test with its sample in the right tube, a bedside test done at the bedside, a scan with the trip
        /// to the scanner), and its result read with the others. A path that stops early (a postponement) is left as it is: the case ends before results matter. The engine still decides.
        /// </summary>
        public static List<PathStep> WithNeededTests(List<PathStep> path, IReadOnlyList<string> needed, Func<string, ProcSense.Core.Clinical.InvestigationDef> find)
        {
            if (path == null || needed == null || needed.Count == 0 || !path.Any(x => x.Verb == "decide_ready")) return path;
            string Test(PathStep x) => x.Params.TryGetValue("test", out var t) ? t : "";
            var ordered = new HashSet<string>(path.Where(x => x.Verb == "order_investigation").Select(Test));
            var viewed = new HashSet<string>(path.Where(x => x.Verb == "view_result").Select(Test));
            var trip = path.FirstOrDefault(x => x.Verb == "order_investigation" && x.Params.ContainsKey("mode"));
            var orders = new List<PathStep>();
            var views = new List<PathStep>();
            PathStep Step(string verb, params (string k, string v)[] p) { var st = new PathStep { Verb = verb }; foreach (var (k, v) in p) st.Params[k] = v; return st; }
            foreach (var test in needed)
            {
                var def = find?.Invoke(test);
                if (def == null) continue;
                if (!ordered.Contains(test))
                {
                    if (def.Kind == "imaging")
                    {
                        var order = Step("order_investigation", ("test", test));
                        foreach (var kv in trip != null ? trip.Params.Where(kv => kv.Key != "test") : DefaultScanTrip) order.Params[kv.Key] = kv.Value;
                        orders.Add(order);
                    }
                    else
                    {
                        orders.Add(Step("order_investigation", ("test", test)));
                        if (def.Kind == "blood" && def.Tube.Length > 0) orders.Add(Step("take_sample", ("test", test), ("tube", def.Tube)));
                        else if (def.Kind == "bedside") orders.Add(Step("perform_bedside_test", ("test", test)));
                    }
                }
                if (!viewed.Contains(test)) views.Add(Step("view_result", ("test", test)));
            }
            if (orders.Count == 0 && views.Count == 0) return path;
            var full = new List<PathStep>(path);
            // the orders go after the path's last order or sample, else before its first wait for results, else before the readiness decision
            int lastOrder = full.FindLastIndex(x => x.Verb == "order_investigation" || x.Verb == "take_sample" || x.Verb == "perform_bedside_test");
            int at = lastOrder >= 0 ? lastOrder + 1 : full.FindIndex(x => x.Verb == "time_skip" || x.Verb == "view_result");
            int decide = full.FindIndex(x => x.Verb == "decide_ready");
            if (at < 0 || at > decide) at = decide;
            full.InsertRange(at, orders);
            // the results are read with the others (after the path's last result read), else just before the readiness decision; the guidance says when to let time pass
            int lastView = full.FindLastIndex(x => x.Verb == "view_result" || x.Verb == "acknowledge_result");
            decide = full.FindIndex(x => x.Verb == "decide_ready");
            int viewAt = lastView >= 0 && lastView < decide ? lastView + 1 : decide;
            full.InsertRange(viewAt, views);
            // with a scan added here "Is essential imaging displayed?" depends on the scan: "Yes" once an imaging report has been viewed, else "Not applicable" (content/checklist/
            // safety_checklist.json time_out.07). STK-S2-C and STK-S2-D failed when it stayed "Not applicable"; STK-S2-A's ultrasound has no approved report, so there it stays "Not applicable".
            // The answer is worked out from the session when the step comes (<see cref="Resolve"/>).
            bool scanAdded = orders.Any(o => o.Verb == "order_investigation" && o.Params.ContainsKey("mode"));
            if (scanAdded)
                for (int i = 0; i < full.Count; i++)
                    if (full[i].Verb == "checklist_item" && full[i].Params.TryGetValue("item", out var item) && item == ImagingItem && full[i].Params.TryGetValue("response", out var r) && r == "na")
                    {
                        var yes = new PathStep { Verb = full[i].Verb };
                        foreach (var kv in full[i].Params) yes.Params[kv.Key] = kv.Value;
                        yes.Params["response"] = ImagingAnswer;
                        full[i] = yes;
                    }
            return full;
        }

        private static bool Matches(PathStep step, LogEntry l) =>
            l.Accepted && l.Verb == step.Verb && step.Params.All(kv => l.Params != null && l.Params.TryGetValue(kv.Key, out var v) && (kv.Value == ImagingAnswer || string.Equals(v, kv.Value, StringComparison.OrdinalIgnoreCase)));

        /// <summary>
        /// The first step of the path the log does not hold yet, and its place (1-based). A step that appears several times (Let a moment pass) needs as many accepted matches.
        /// Null when every step is done.
        /// </summary>
        /// <summary>The path's steps the log does not hold yet, in order.</summary>
        public static List<PathStep> Remaining(List<PathStep> path, IEnumerable<LogEntry> log)
        {
            var left = new List<PathStep>();
            if (path == null) return left;
            var entries = (log ?? Enumerable.Empty<LogEntry>()).Where(l => l.Accepted).ToList();
            var used = new bool[entries.Count];
            foreach (var step in path)
            {
                int at = -1;
                for (int j = 0; j < entries.Count; j++) if (!used[j] && Matches(step, entries[j])) { at = j; break; }
                if (at < 0) left.Add(step); else used[at] = true;
            }
            return left;
        }

        public static PathStep Next(List<PathStep> path, IEnumerable<LogEntry> log, out int index)
        {
            index = 0;
            if (path == null) return null;
            var entries = (log ?? Enumerable.Empty<LogEntry>()).Where(l => l.Accepted).ToList();
            var used = new bool[entries.Count];
            for (int i = 0; i < path.Count; i++)
            {
                int at = -1;
                for (int j = 0; j < entries.Count; j++) if (!used[j] && Matches(path[i], entries[j])) { at = j; break; }
                if (at < 0) { index = i + 1; return path[i]; }
                used[at] = true;
            }
            return null;
        }

        /// <summary>The button for a step: the catalogue entry with this verb whose fixed parameters all agree with the step, the most specific first.</summary>
        public static CatalogueEntry Button(PathStep step, InteractionCatalogue catalogue) =>
            step == null || catalogue == null ? null :
            catalogue.Entries.Values.Where(e => e.Verb == step.Verb && e.Params.All(kv => step.Params.TryGetValue(kv.Key, out var v) && string.Equals(v, kv.Value, StringComparison.OrdinalIgnoreCase)))
                     .OrderByDescending(e => e.Params.Count).FirstOrDefault();

        /// <summary>
        /// What to pick on the button's form, in words: the step's parameters the button does not fix ("pick “Abdomen”", "answer “Yes”", "60 minutes"). Empty when the button needs no form.
        /// <paramref name="name"/> turns a test id into its name (the investigation catalogue in the game).
        /// </summary>
        public static string FormWords(PathStep step, CatalogueEntry button, Func<string, string> name = null)
        {
            if (step == null) return "";
            var free = step.Params.Where(kv => button == null || !button.Params.ContainsKey(kv.Key)).ToList();
            if (free.Count == 0) return "";
            var parts = new List<string>();
            foreach (var kv in free)
            {
                string v = kv.Value;
                switch (kv.Key)
                {
                    case "minutes": parts.Add(v + " minutes"); break;
                    case "response": parts.Add("answer “" + (v == "na" ? "Not applicable" : TrainingBoardText.Words(v)) + "”"); break;
                    case "test": parts.Add("“" + (name?.Invoke(v) ?? Say(v)) + "”"); break;
                    case "tube": parts.Add("the “" + Say(v) + "” tube"); break;
                    case "asa": parts.Add("ASA grade “" + v + "”"); break;
                    case "items": parts.Add(ListWords(v)); break;
                    case "detail": parts.Add("“" + Say(v) + "”"); break;
                    case "q": break;
                    case "a": parts.Add("answer “" + TrainingBoardText.Words(v) + "”"); break;
                    case "reason": parts.Add("reason: “" + v + "”"); break;
                    default:
                        if (v == "true" || v == "false") continue;   // score forms: handled below
                        parts.Add("“" + Say(v) + "”");
                        break;
                }
            }
            var flags = free.Where(kv => kv.Value == "true" || kv.Value == "false").ToList();
            if (flags.Count > 0)
            {
                var yes = flags.Where(kv => kv.Value == "true").Select(kv => TrainingBoardText.Words(kv.Key)).ToList();
                parts.Add(yes.Count == 0 ? "every question “No”" : "“Yes” for " + string.Join(", ", yes) + ", the rest “No”");
            }
            return string.Join(", ", parts.Where(p => p.Length > 0));
        }

        /// <summary>"age_over_60:no,bmi_over_30:yes" in words: "“Yes” for Bmi over 30, every other item “No”".</summary>
        private static string ListWords(string items)
        {
            var pairs = items.Split(',').Select(x => x.Split(':')).Where(x => x.Length == 2).ToList();
            if (pairs.Count == 0) return "“" + items + "”";
            var yes = pairs.Where(x => x[1] == "yes").Select(x => TrainingBoardText.Words(x[0])).ToList();
            return yes.Count == 0 ? "every item “No”" : "“Yes” for " + string.Join(", ", yes) + ", every other item “No”";
        }
    }
}
