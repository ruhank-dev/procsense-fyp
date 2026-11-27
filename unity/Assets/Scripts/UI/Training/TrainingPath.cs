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
            foreach (var kv in cases)
            {
                var list = new List<PathStep>();
                if (kv.Value is List<object> steps)
                    foreach (var s in steps.OfType<Dictionary<string, object>>())
                    {
                        var step = new PathStep { Verb = s.TryGetValue("verb", out var v) ? v as string ?? "" : "" };
                        if (s.TryGetValue("params", out var p) && p is Dictionary<string, object> map)
                            foreach (var pv in map) step.Params[pv.Key] = Convert.ToString(pv.Value, System.Globalization.CultureInfo.InvariantCulture);
                        list.Add(step);
                    }
                paths.Cases[kv.Key] = list;
            }
            return paths;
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

        public List<PathStep> For(string caseId) => caseId != null && Cases.TryGetValue(caseId, out var p) ? p : null;

        private static bool Matches(PathStep step, LogEntry l) =>
            l.Accepted && l.Verb == step.Verb && step.Params.All(kv => l.Params != null && l.Params.TryGetValue(kv.Key, out var v) && string.Equals(v, kv.Value, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// The first step of the path the log does not hold yet, and its place (1-based). A step that appears several times (Let a moment pass) needs as many accepted matches.
        /// Null when every step is done.
        /// </summary>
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
