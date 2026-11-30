using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.Core;
using ProcSense.Core.Observation;
using ProcSense.VR.Bridge;

namespace ProcSense.VR.UI.Training
{
    /// <summary>One line of the board: the step, its state as the engine has it (done, active, open, waiting, missed, not_needed) and a short note (why it waits or is not needed).</summary>
    public sealed class BoardStep
    {
        public string Id = "", Kind = "", Label = "", State = "", Note = "", How = "";
    }

    public sealed class BoardSection
    {
        public string Id = "", Title = "";
        public List<BoardStep> Steps = new List<BoardStep>();
        public int Done => Steps.Count(s => s.State == "done");
        public int Counted => Steps.Count(s => s.State != "not_needed");
    }

    /// <summary>What the board shows. <see cref="Visible"/> is false in the examination: no goal list, no objective, no reasons.</summary>
    public sealed class BoardModel
    {
        public bool Visible;
        public string Objective = "", ObjectiveId = "", Progress = "", Feedback = "";
        public List<BoardSection> Sections = new List<BoardSection>();
        public List<string> Blocked = new List<string>();
        public IEnumerable<BoardStep> AllSteps => Sections.SelectMany(s => s.Steps);
    }

    /// <summary>
    /// The training board's content (P3-TRN-03) from the running session only: the engine's goals (with what each waits for), its scenario stages, the ward checklist ticks and the lines it lists as
    /// not needed with the reason id (P3-TRN-02), the last refusal and the active blockers. The guide (content/ui/training_guide.json) gives the order, section, how-to and the words of each reason.
    /// Nothing here decides completion. In the examination (<see cref="ModeGate.PracticeAids"/> off) the model is empty and invisible.
    /// </summary>
    public static class TrainingBoardText
    {
        public static BoardModel Build(Session s, TrainingGuide guide)
        {
            var m = new BoardModel();
            if (s == null || guide == null || !s.PracticeAids) return m;
            m.Visible = true;
            var o = s.Observable;
            string scenario = s.Case.Scenario;

            var rows = new Dictionary<string, BoardStep>();
            foreach (var g in o.Goals)
            {
                string state = g.State == "complete" ? "done" : g.State == "missed" ? "missed" : g.Waiting.Count > 0 ? "waiting" : "open";
                string note = state == "waiting" ? "First: " + string.Join(", ", g.Waiting.Select(id => guide.Find(id)?.Label ?? id)) : state == "missed" ? "Missed at " + g.At : "";
                rows[g.Id] = new BoardStep { Id = g.Id, Kind = "goal", Label = g.Label, State = state, Note = note };
            }
            foreach (var st in s.FlowStages)
            {
                string state = st.State == "done" ? "done" : st.State == "skipped" ? "not_needed" : st.State == "active" ? "active" : "open";
                string note = st.State == "suspended" ? "Paused while an emergency is handled" : st.State == "skipped" ? "Skipped for this case" : "";
                rows[st.Id] = new BoardStep { Id = st.Id, Kind = "stage", Label = st.Title, State = state, Note = note };
            }
            var ward = s.Ward;
            if (ward != null)
                foreach (var item in ward.Items)
                {
                    bool ticked = ward.Ticked.Contains(item.Id);
                    bool holds = ticked && ward.Verified(item.Id);
                    rows["ward." + item.Id] = new BoardStep
                    {
                        Id = "ward." + item.Id, Kind = "ward_item", Label = item.Label, State = holds ? "done" : "open",
                        Note = ticked && !holds ? "Ticked, but the check does not hold yet" : "",
                    };
                }
            foreach (var x in o.Inactive ?? new InactiveGoal[0])
            {
                var entry = guide.Find(x.Id);
                if (!rows.TryGetValue(x.Id, out var row)) rows[x.Id] = row = new BoardStep { Id = x.Id, Kind = x.Kind, Label = entry?.Label ?? x.Id };
                row.State = "not_needed";
                row.Note = "Not needed: " + guide.ReasonText(x.ReasonId);
            }

            // the guide gives the order and the section; a step the engine does not publish (a goal not triggered yet) is never shown
            foreach (var (id, title) in guide.Sections)
            {
                var section = new BoardSection { Id = id, Title = title };
                foreach (var e in guide.Entries.Where(e => e.Section == id && (e.Scenarios.Count == 0 || e.Scenarios.Contains(scenario))).OrderBy(e => e.Order))
                    if (rows.TryGetValue(e.Id, out var row)) section.Steps.Add(row);
                if (section.Steps.Count > 0) m.Sections.Add(section);
            }

            // The next thing the trainee can DO (play test 27 Nov): an open goal, then a ward checklist line not yet ticked and verified, then a goal still waiting for something. The
            // engine's scenario stages (S1.05 Investigations, S1.18 Deterioration branches …) are progress markers that close on engine events, not actions, so they are never "next":
            // choosing them sent the trainee back to "Investigations" after the readiness decision.
            // Goals in the guide's walkthrough order, not the board's section order (Quest test 27 Nov: fasting, step 2 of the walkthrough, came after the examination and the ASA grade);
            // an emergency escalation, when the engine opens one, comes before everything.
            int Rank(BoardStep r) => r.Id == "G-SENIOR-NOW" ? -1 : guide.Find(r.Id)?.Order ?? int.MaxValue;
            var next = m.AllSteps.Where(r => r.Kind == "goal" && r.State == "open").OrderBy(Rank).FirstOrDefault()
                       ?? m.AllSteps.FirstOrDefault(r => r.Kind == "ward_item" && r.State == "open")
                       ?? m.AllSteps.Where(r => r.Kind == "goal" && r.State == "waiting").OrderBy(Rank).FirstOrDefault();
            m.ObjectiveId = next?.Id ?? "";
            m.Objective = next != null ? next.Label : AllDone;

            int goalsDone = o.Goals.Count(g => g.State == "complete"), goals = o.Goals.Count;
            int done = m.AllSteps.Count(r => r.State == "done"), counted = m.AllSteps.Count(r => r.State != "not_needed");
            m.Progress = "Goals " + goalsDone + " of " + goals + "  |  Steps " + done + " of " + counted;

            if (o.BlockMessage.Length > 0) m.Feedback = o.BlockMessage;
            else if (o.LastRejection.Length > 0) m.Feedback = HintTexts.For(o.LastRejection);
            else if (!string.IsNullOrEmpty(o.Hint)) m.Feedback = o.Hint;
            m.Blocked = (o.Unavailable ?? new UnavailableAction[0]).Select(u => u.Message).Where(t => t.Length > 0).Distinct().ToList();
            var path = PathsOrCurrent?.For(s.Case.Id);
            if (path != null && path.Count > 0) UsePath(m, s, path);
            return m;
        }

        /// <summary>The cases' correct paths the board lists (tests may set their own).</summary>
        public static TrainingPaths Paths = null;

        /// <summary>Whether a kind of person or thing is in the game (tests set their own).</summary>
        public static Func<string, bool> Present = ProcSense.VR.Interaction.StepPlace.Present;
        public static Func<bool> WardBoard = ProcSense.VR.Interaction.StepPlace.WardBoardPresent;
        private static TrainingPaths PathsOrCurrent => Paths ?? TrainingPaths.Current;

        /// <summary>
        /// Quest test 29 Nov 2026: "the step by step guidance does not contain all the steps": the board listed the generic walkthrough (45 steps for every case) while the guidance led through the
        /// case's own correct path (13 steps for SC-6). A case with a path now lists exactly that path, every step as the stand screen tab and button that does it, grouped by part of the work, so the
        /// board, the guidance line, the stand screen and the hint always name the same step.
        /// </summary>
        public static void UsePath(BoardModel m, Session s, List<PathStep> path)
        {
            var next = TrainingPaths.Next(path, s.Log?.Entries, out int index);
            int current = next == null ? path.Count : index - 1;   // 0-based; == Count when every step is done
            ProcSense.VR.Interaction.InteractionCatalogue catalogue = null;
            try { catalogue = ProcSense.VR.Interaction.InteractionCatalogue.Current; } catch (System.Exception) { }
            ProcSense.VR.UI.Tablet.TabletLayout layout = null;
            try { layout = ProcSense.VR.Views.TabletView.Layout; } catch (System.Exception) { }
            m.Sections = new List<BoardSection>();
            BoardSection section = null;
            for (int i = 0; i < path.Count; i++)
            {
                var step = TrainingPaths.Resolve(path[i], s);
                // where it is done (Quest test 29 Nov 2026, second round): the stand screen keeps its own work, the rest is done at the person or thing that carries it
                var place = ProcSense.VR.Interaction.StepPlace.For(step.Verb, step.Params, catalogue, layout, Present, WardBoard);
                string tabId = place.TabId, tab = place.Tab?.Label ?? "";
                string button = place.Button.Length > 0 ? place.Button : Words(step.Verb);
                string form = TrainingPaths.FormWords(step, TrainingPaths.Button(step, catalogue));
                if (step.Verb == "wait") { button = "Let a moment pass"; }
                string where = place.Where == ProcSense.VR.Interaction.StepPlace.Kind.Entity ? GuidanceArrow.Who(place.EntityTypes[0])
                             : place.Where == ProcSense.VR.Interaction.StepPlace.Kind.WardBoard ? "the ward checklist board" : "the stand screen";
                string sectionId = where + "|" + tabId;
                if (section == null || section.Id != sectionId)
                {
                    var (part, _) = ProcSense.VR.Flow.FlowPanel.Section(tabId);
                    section = new BoardSection { Id = sectionId, Title = "At " + where + ": " + (part.Length > 0 ? part : "other steps") };
                    m.Sections.Add(section);
                }
                string how = place.Where == ProcSense.VR.Interaction.StepPlace.Kind.Entity
                    ? "Go to " + where + ", point at " + (GuidanceArrow.IsPerson(place.EntityTypes[0]) || place.EntityTypes[0] == "patient" ? "them" : "it") + " and pull the trigger, then press “" + button + "”"
                    : place.Where == ProcSense.VR.Interaction.StepPlace.Kind.WardBoard ? "At the ward checklist board on the wall press “" + button + "”"
                    : (tab.Length > 0 ? "On the stand screen open the “" + tab + "” tab and press “" + button + "”" : "On the stand screen press “" + button + "”");
                section.Steps.Add(new BoardStep
                {
                    Id = "path." + i, Kind = "path", State = i < current ? "done" : i == current ? "active" : "open",
                    Label = (i + 1) + ". " + button + (form.Length > 0 ? " (" + form + ")" : ""),
                    How = how + (place.HasForm ? (form.Length > 0 ? "; on the form: " + form + ", then “Send”." : "; fill in the form, then “Send”.") : "."),
                });
            }            m.ObjectiveId = current < path.Count ? "path." + current : "";
            m.Objective = current < path.Count ? m.Sections.SelectMany(x => x.Steps).ElementAt(current).How : AllDone;   // the step itself, worked out now (the guidance line updates a frame later)
            m.Progress = "Step " + System.Math.Min(current + 1, path.Count) + " of " + path.Count + "  |  " + current + " done";
        }

        public const string AllDone = "Everything at the bedside is done: submit the patient to theatre when you are ready.";

        /// <summary>
        /// What to DO for a step, as one instruction (play test 27 Nov: "Next: Identity confirmed" named the outcome, not the action): the guide's menu how-to without its tablet-tab prefix
        /// and the "(tablet)" notes ("Ask name and date of birth, read wristband, open notes, then confirm identity."), or the step's label when the guide has no how-to.
        /// </summary>
        public static string Instruction(TrainingGuide guide, string stepId, string fallback = "")
        {
            var e = guide?.Find(stepId);
            string how = e?.HowMenu ?? "";
            if (how.Length == 0) return string.IsNullOrEmpty(fallback) ? e?.Label ?? stepId ?? "" : fallback;
            how = System.Text.RegularExpressions.Regex.Replace(how, @"^\s*[A-Za-z ]+? tab:\s*", "");
            how = System.Text.RegularExpressions.Regex.Replace(how, @"\s*\((tablet|on the tablet)\)", "");
            how = how.Trim();
            return how.Length > 0 ? char.ToUpperInvariant(how[0]) + how.Substring(1) : e.Label;
        }

        /// <summary>
        /// The actions a step's how-to names, in order, as catalogue entries ("Ask name and date of birth, Read wristband, Open notes, then Confirm identity" gives four). Fragments that name no
        /// catalogue button are left out. Quest test 27 Nov: the trainee wanted one action at a time, not the whole sentence.
        /// </summary>
        public static List<ProcSense.VR.Interaction.CatalogueEntry> Actions(TrainingGuide guide, string stepId, ProcSense.VR.Interaction.InteractionCatalogue catalogue)
        {
            var list = new List<ProcSense.VR.Interaction.CatalogueEntry>();
            var e = guide?.Find(stepId);
            if (e == null || catalogue == null || string.IsNullOrEmpty(e.HowMenu)) return list;
            var tab = System.Text.RegularExpressions.Regex.Match(e.HowMenu, @"^\s*([A-Za-z ]+?) tab").Groups[1].Value.Trim().ToLowerInvariant();
            string how = Plain(System.Text.RegularExpressions.Regex.Replace(e.HowMenu, @"^\s*[A-Za-z ]+? tab:\s*", ""));
            // every button whose label appears in the sentence, in the order the sentence names them; the step's own tab first, a longer label before one it contains
            var found = new List<(int at, int end, ProcSense.VR.Interaction.CatalogueEntry entry)>();
            foreach (var x in catalogue.Entries.Values.OrderByDescending(x => x.Tab == tab).ThenByDescending(x => Plain(x.Label).Length))
            {
                string label = Plain(x.Label);
                if (label.Length < 4) continue;
                int at = how.IndexOf(label, System.StringComparison.OrdinalIgnoreCase);
                if (at < 0 || found.Any(f => at < f.end && f.at < at + label.Length)) continue;   // overlaps a label already found
                found.Add((at, at + label.Length, x));
            }
            list.AddRange(found.OrderBy(f => f.at).Select(f => f.entry));
            return list;
        }

        /// <summary>
        /// What the how-to says about an action after naming it, up to the next action it names ("Examine, region by region, starting away from the painful area" gives "region by region,
        /// starting away from the painful area"; "Order a test, only those this patient needs" gives "only those this patient needs"). Empty when it says nothing more.
        /// </summary>
        public static string Detail(TrainingGuide guide, string stepId, ProcSense.VR.Interaction.CatalogueEntry action, ProcSense.VR.Interaction.InteractionCatalogue catalogue)
        {
            var e = guide?.Find(stepId);
            if (e == null || action == null || string.IsNullOrEmpty(e.HowMenu)) return "";
            string how = Plain(System.Text.RegularExpressions.Regex.Replace(e.HowMenu, @"^\s*[A-Za-z ]+? tab:\s*", ""));
            string label = Plain(action.Label);
            int at = how.IndexOf(label, System.StringComparison.OrdinalIgnoreCase);
            if (at < 0) return "";
            string rest = how.Substring(at + label.Length);
            int stop = rest.Length;
            foreach (var other in Actions(guide, stepId, catalogue))
            {
                if (other == action) continue;
                int o = rest.IndexOf(Plain(other.Label), System.StringComparison.OrdinalIgnoreCase);
                if (o >= 0 && o < stop) stop = o;
            }
            rest = rest.Substring(0, stop);
            rest = System.Text.RegularExpressions.Regex.Replace(rest, @"^[\s,;:?]+|[\s,;]*(then|and)?[\s,;(]*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim().TrimEnd(')', '.');
            return rest.Length > 2 ? rest : "";
        }

        /// <summary>
        /// For the examination goals, the next finding this case still hides, as the button and the form choice that reveal it (Quest test 27 Nov: "Examine" stayed the next action for
        /// ever because the goal also needed Murphy's test, which the guide never named). Regions away from the painful area come first, the painful one and Murphy's test last.
        /// Null for any other step, or when nothing is left. The choice is a key of the form (region or item) and its value.
        /// </summary>
        public static ProcSense.VR.Interaction.CatalogueEntry ExamNext(string stepId, ProcSense.Core.Content.CaseFile file, ProcSense.VR.Interaction.InteractionCatalogue catalogue,
                                                                      IEnumerable<ProcSense.Core.Logging.LogEntry> log, out string choiceKey, out string choice)
        {
            choiceKey = choice = "";
            if (file == null || catalogue == null) return null;
            string prefix = stepId == "G-EXAM-REGIONS" ? "examine:" : stepId == "G-EXAM-AIRWAY" ? "airway_check:" : null;
            if (prefix == null) return null;
            var done = (log ?? Enumerable.Empty<ProcSense.Core.Logging.LogEntry>()).Where(l => l.Accepted).ToList();
            string param = prefix == "examine:" ? "region" : "item", verb = prefix.TrimEnd(':');
            var keys = file.Examination
                .SelectMany(x => x.DiscloseOn.Where(k => k.StartsWith(prefix)).Select(k => (what: k.Substring(prefix.Length), rank: k == "examine:murphy" ? 2 : x.Painful ? 1 : 0)))
                .OrderBy(k => k.rank).Select(k => k.what).Distinct();
            foreach (var what in keys)
            {
                if (what == "murphy")
                {
                    if (done.Any(l => l.Verb == "murphy_test")) continue;
                    return catalogue.Entries.Values.FirstOrDefault(e => e.Verb == "murphy_test");
                }
                if (done.Any(l => l.Verb == verb && l.Params != null && l.Params.TryGetValue(param, out var v) && v == what)) continue;
                choiceKey = param; choice = what;
                return catalogue.Entries.Values.FirstOrDefault(e => e.Verb == verb);
            }
            return null;
        }

        /// <summary>A form value as words: "mouth_opening" gives "Mouth opening".</summary>
        public static string Words(string value) => string.IsNullOrEmpty(value) ? "" : char.ToUpperInvariant(value[0]) + value.Substring(1).Replace('_', ' ');

        /// <summary>A label or how-to without "(tablet)" notes, the trailing dot or ellipsis, and doubled spaces.</summary>
        private static string Plain(string s) =>
            System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s*\((tablet|on the tablet)\)", ""), @"\s+", " ").Trim().TrimEnd('.', '…', ' ');

        /// <summary>True when the session log already holds an accepted action with this entry's verb and parameters.</summary>
        public static bool Done(ProcSense.VR.Interaction.CatalogueEntry entry, IEnumerable<ProcSense.Core.Logging.LogEntry> log) =>
            log != null && log.Any(l => l.Accepted && l.Verb == entry.Verb && entry.Params.All(p => l.Params != null && l.Params.TryGetValue(p.Key, out var v) && v == p.Value));

        /// <summary>The next action of a step: the first named action not yet done (null when the how-to names none, or all are done). <paramref name="index"/> and <paramref name="count"/> say where it stands.</summary>
        public static ProcSense.VR.Interaction.CatalogueEntry NextAction(TrainingGuide guide, string stepId, ProcSense.VR.Interaction.InteractionCatalogue catalogue,
                                                                        IEnumerable<ProcSense.Core.Logging.LogEntry> log, out int index, out int count)
        {
            var actions = Actions(guide, stepId, catalogue);
            count = actions.Count; index = 0;
            for (int i = 0; i < actions.Count; i++) if (!Done(actions[i], log)) { index = i + 1; return actions[i]; }
            // every named action has been done once but the step is still open: an action made through a form is done again with another choice (examine region by region, view each
            // result, order each test), so it stays the next action until the engine closes the step
            for (int i = actions.Count - 1; i >= 0; i--) if (actions[i].HasForm) { index = i + 1; return actions[i]; }
            return null;
        }

        /// <summary>The how-to of a step in the input mode the trainee uses ("menu" or "voice"), with its explanation.</summary>
        public static string HowTo(TrainingGuide guide, string stepId, string inputMode)
        {
            var e = guide?.Find(stepId);
            if (e == null) return "";
            string how = inputMode == "voice"
                ? e.HowVoice + (e.VoiceExample.Length > 0 ? "\nSay: \"" + e.VoiceExample + "\"" : "")
                : e.HowMenu;
            return how + (e.Explanation.Length > 0 ? "\nWhy: " + e.Explanation : "");
        }

        public static string Mark(string state)
        {
            switch (state)
            {
                case "done": return "[done]";
                case "active": return "[now]";
                case "waiting": return "[wait]";
                case "missed": return "[missed]";
                case "not_needed": return "[n/a]";
                default: return "[ ]";
            }
        }
    }
}
