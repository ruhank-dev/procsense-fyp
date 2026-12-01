using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ProcSense.VR.Bridge;
using ProcSense.VR.Interaction;
using ProcSense.VR.Settings;
using ProcSense.VR.UI.Theme;
using TMPro;
using UnityEngine;

namespace ProcSense.VR.UI.Training
{
    /// <summary>
    /// The guidance arrow (owner's request after the Quest test of 23 November 2026; training only): there are many panels, so an arrow in front of the trainee points to where the next step is
    /// done, a marker bobs above that person or thing, and a line under the arrow names the step ("Next: Ask permission to examine · the patient"). The target comes from content: the step's
    /// how-to in the training guide ("Assess tab: Ask permission to examine…") names a tablet tab and an action; the interaction catalogue knows which person or thing carries that action; the
    /// nearest such <see cref="Interactable"/> is the target. When it is not in a loaded room the arrow stays hidden and the line says so. Close to the target, or with its panel open, the arrow
    /// steps aside and only the marker stays. Never in the examination.
    /// </summary>
    public sealed class GuidanceArrow : MonoBehaviour
    {
        public const float AheadMetres = .8f, BelowEyes = .28f, ArriveMetres = 1.3f, MarkerAbove = .35f;

        public Func<Transform> Head = () => Camera.main != null ? Camera.main.transform : null;
        public Func<string> Objective = () => GuidedPractice.Instance != null ? GuidedPractice.Instance.Current : "";
        public Func<bool> Playing = () => ProcSense.VR.Flow.MenuFlow.Current != null && ProcSense.VR.Flow.MenuFlow.Current.Phase == ProcSense.VR.Flow.MenuPhase.Playing;
        public TrainingGuide Guide;
        public InteractionCatalogue Catalogue;

        public Interactable Target { get; private set; }
        /// <summary>Where the arrow points: the target's anchor, or the ward checklist board or the tablet when nobody of that kind is in the room.</summary>
        public Transform TargetPoint { get; private set; }
        public string TargetType { get; private set; } = "";
        public string Line { get; private set; } = "";
        /// <summary>The catalogue entry the trainee should press next (the contextual panel highlights it); empty when none.</summary>
        public static string NextEntryId { get; private set; } = "";
        /// <summary>The form choice the guidance names for that entry (region or item, and its value); empty when it names none.</summary>
        /// <summary>Everything the form of that entry should hold, as the guidance names it (the path step's parameters); empty when nothing.</summary>
        public static Dictionary<string, string> NextParams { get; private set; } = new Dictionary<string, string>();
        /// <summary>True when the next step must wait for a colleague (the trainee should press nothing yet).</summary>
        public static bool NextWait { get; private set; }
        /// <summary>The next step answers something happening now (an event's expected response), not the recorded path.</summary>
        public static bool NextUrgent { get; private set; }
        public static string UrgentWhy => TrainingPaths.UrgentWhy;

        /// <summary>True when this step lets time pass: "Let time pass" or "Let a moment pass", or a step that has to wait for a result, a colleague or the nurse.</summary>
        private static bool TimePasses(PathStep step, ProcSense.Core.Session s)
        {
            if (step.Verb == "time_skip" || step.Verb == "wait") return true;
            try
            {
                var check = ProcSense.VR.Bridge.CheckCache.Check(s, new ProcSense.Core.Actions.SimAction(step.Verb, "patient", ProcSense.Core.Actions.Channel.Vr, new Dictionary<string, string>(step.Params)));
                return !check.Accepted && (check.Reason == "ITEM_OUT_OF_ORDER" || check.Reason == "NOT_GIVEN" || check.Reason == "NOT_READY");
            }
            catch (Exception) { return false; }
        }
        /// <summary>The engine's reason for the wait (ITEM_OUT_OF_ORDER: a colleague answers first; NOT_GIVEN: the medicine is being given; NOT_READY: the result is not back).</summary>
        public static string NextWaitReason { get; private set; } = "";
        /// <summary>Why the engine would refuse the next step now, in words; empty when it would accept it.</summary>
        public static string NextBlocked { get; private set; } = "";
        /// <summary>The tablet tab of the next button ("ask", "consent", …), for the section the board shows.</summary>
        public static string NextTab => NextEntryId.Contains(".") ? NextEntryId.Substring(0, NextEntryId.IndexOf('.')) : "";
        /// <summary>Where the trainee stands on the case's correct path (1-based) and its length; 0 when the case has none.</summary>
        public static int PathIndex, PathCount;
        /// <summary>The cases' correct paths (content); tests may set their own.</summary>
        public TrainingPaths Paths = TrainingPaths.Current;

        private static string TestName(string id)
        {
            var host = ProcSense.VR.Bridge.SimulationHost.Instance;
            var def = host?.InvestigationCatalogue.FirstOrDefault(t => t.Id == id);
            return def != null && !string.IsNullOrEmpty(def.Label) ? def.Label : TrainingBoardText.Words(id);
        }

        public static string NextChoiceKey { get; private set; } = "";
        /// <summary>The next action in full (verb and every parameter), the stand screen's tab (id and label) and button that make it, and the step in words without "Next · where:".</summary>
        public static string NextVerb { get; private set; } = "";
        public static Dictionary<string, string> NextActionParams { get; private set; } = new Dictionary<string, string>();
        public static string StandTabId { get; private set; } = "";
        public static string StandTab { get; private set; } = "";
        public static string StandButton { get; private set; } = "";
        public static string StepText { get; private set; } = "";
        /// <summary>Where the next action is done (the stand screen, a person or thing, the ward checklist board); true when it is the stand screen.</summary>
        public static StepPlace Place { get; private set; } = new StepPlace();
        public static bool NextAtStand { get; private set; }
        /// <summary>The tablet tab the next action belongs to, wherever it is done (the part of the work it is).</summary>
        public static string PlaceTabId { get; private set; } = "";

        private static ProcSense.VR.UI.Tablet.TabletLayout SafeLayout() { try { return ProcSense.VR.Views.TabletView.Layout; } catch (Exception) { return null; } }

        /// <summary>The nearest live person or thing of any of these kinds.</summary>
        public static Interactable Nearest(IEnumerable<string> types, Vector3 from) =>
            Interactable.All.Where(i => i != null && i.isActiveAndEnabled && types.Contains(i.EntityType) && InteractableSelector.Bounds(i, out _))
                            .OrderBy(i => (i.PanelAnchor.position - from).sqrMagnitude).FirstOrDefault();

        public static bool IsPerson(string type) => type == "nurse" || type == "doctor" || type == "anaesthetist" || type == "porter" || type == "theatre_team";

        private static string Possessive(string type) => type == "records" ? "the notes'" : type == "theatre_team" ? "the theatre team's" : Who(type) + "'s";

        /// <summary>" in the operating theatre" when the person is in another room than the trainee, else "".</summary>
        private static string RoomWords(string scene)
        {
            var loader = FindAnyObjectByType<ProcSense.VR.Boot.RoomLoader>();
            if (loader == null || string.IsNullOrEmpty(scene) || loader.CurrentRoom == scene) return "";
            return scene == "OT" ? " in the operating theatre" : scene == "Corridor" ? " in the corridor" : scene == "PatientBay" ? " in the patient bay" : "";
        }

        private static (ProcSense.VR.UI.Tablet.TabletTab Tab, ProcSense.VR.UI.Tablet.TabletEntry Entry, int Index)? SafeLocate(string verb, Dictionary<string, string> p)
        {
            try { return ProcSense.VR.Views.TabletView.Layout.Locate(verb, p); } catch (Exception) { return null; }
        }

        /// <summary>
        /// The training hint (Quest test 29 Nov 2026: "when pressed hint it says something else than the step shown"): the same step the guidance line, the stand screen and the board show, with
        /// why that part of the work matters. Empty when there is no step to do.
        /// </summary>
        public static string Explain()
        {
            if (StepText.Length == 0) return "";
            var (_, why) = ProcSense.VR.Flow.FlowPanel.Section(PlaceTabId);
            string text = char.ToUpperInvariant(StepText[0]) + StepText.Substring(1);
            return text + (why.Length > 0 ? "\nWhy: " + why : "");
        }

        /// <summary>A button's words without the "(tablet)" note and the trailing dots.</summary>
        public static string CleanLabel(string label) => Regex.Replace(label ?? "", @"\s*\((tablet|on the tablet)\)", "").TrimEnd('.', '…', ' ');
        public static string NextChoice { get; private set; } = "";
        public bool ArrowShown => _arrow != null && _arrow.activeSelf;
        public bool MarkerShown => _marker != null && _marker.activeSelf;

        private GameObject _arrow, _marker;
        private TMP_Text _label;
        private Canvas _labelCanvas;

        // ------------------------------------------------------------- the target, from content

        /// <summary>The entity type where a guide step is done: the catalogue action named in its how-to, else the person or thing carrying most of that tab's actions (ward items: the nurse;
        /// theatre checks: the theatre team). Null when the step is not done at a person or thing (debrief).</summary>
        public static string EntityFor(GuideEntry step, InteractionCatalogue catalogue)
        {
            if (step == null || catalogue == null || string.IsNullOrEmpty(step.HowMenu)) return null;
            var m = Regex.Match(step.HowMenu, @"^\s*([A-Za-z ]+?) tab");
            if (!m.Success) return null;
            string tab = m.Groups[1].Value.Trim().ToLowerInvariant();
            if (tab == "debrief") return null;
            if (tab == "checklist") return (step.Section ?? "").Contains("theatre") || (step.Section ?? "").Contains("who") ? "theatre_team" : "nurse";
            var owners = new Dictionary<string, string>();
            foreach (var e in catalogue.Entities.Values) foreach (var g in e.Groups) foreach (var id in g.Entries) if (!owners.ContainsKey(id)) owners[id] = e.Id;
            var named = catalogue.Entries.Values.Where(x => x.Tab == tab && x.Label.Length > 3 && step.HowMenu.IndexOf(x.Label.TrimEnd('.', '…', ' '), StringComparison.OrdinalIgnoreCase) >= 0)
                                         .OrderByDescending(x => x.Label.Length).FirstOrDefault();
            if (named != null && owners.TryGetValue(named.Id, out var who)) return who;
            return catalogue.Entries.Values.Where(x => x.Tab == tab && owners.ContainsKey(x.Id)).GroupBy(x => owners[x.Id]).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }

        /// <summary>The nearest live interactable of a type to a point, or null.</summary>
        public static Interactable Nearest(string type, Vector3 from, IEnumerable<Interactable> all) =>
            all.Where(i => i != null && i.isActiveAndEnabled && i.EntityType == type).OrderBy(i => (i.PanelAnchor.position - from).sqrMagnitude).FirstOrDefault();

        public static string Who(string type)
        {
            switch (type)
            {
                case "patient": return "the patient";
                case "nurse": return "the nurse";
                case "doctor": return "the doctor";
                case "anaesthetist": return "the anaesthetist";
                case "porter": return "reception";
                case "monitor": return "the monitor";
                case "records": return "the notes and results";
                case "theatre_team": return "the theatre team";
                default: return type ?? "";
            }
        }

        // ------------------------------------------------------------- showing it

        private void Build()
        {
            if (_arrow != null) return;
            var colour = UiTheme.Current.Action;
            _arrow = new GameObject("Guidance arrow", typeof(MeshFilter), typeof(MeshRenderer));
            _arrow.transform.SetParent(transform, false);
            _arrow.GetComponent<MeshFilter>().sharedMesh = ArrowMesh(.22f);
            var r = _arrow.GetComponent<MeshRenderer>(); r.sharedMaterial = Material(colour); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            _marker = new GameObject("Guidance marker", typeof(MeshFilter), typeof(MeshRenderer));
            _marker.transform.SetParent(transform, false);
            _marker.GetComponent<MeshFilter>().sharedMesh = ArrowMesh(.14f);
            var mr = _marker.GetComponent<MeshRenderer>(); mr.sharedMaterial = r.sharedMaterial; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _labelCanvas = ProcSense.VR.UI.Kit.Kit.Canvas("Guidance line", transform, new Vector2(560, 64), AheadMetres);
            ProcSense.VR.UI.Kit.Kit.Panel(_labelCanvas.transform, "Panel", Vector2.zero, new Vector2(560, 64), GlassPanel.Style.Dark, null, 32);
            _label = ProcSense.VR.UI.Kit.Kit.Text(_labelCanvas.transform, "Text", "", new Vector2(16, 0), new Vector2(528, 64), ProcSense.VR.UI.Kit.TextStyle.Caption, UiTheme.Current.TextPrimary, TextAlignmentOptions.Center);
            _label.verticalAlignment = VerticalAlignmentOptions.Middle;
            _label.enableAutoSizing = true; _label.fontSizeMin = 12; _label.fontSizeMax = _label.fontSize;
            NoRays(_labelCanvas);
            Show(false, false);
        }

        private static Material _material;
        private static Material Material(Color c)
        {
            if (_material != null) return _material;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            _material = new Material(shader) { name = "Guidance arrow" };
            _material.color = c;
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", c);
            return _material;
        }

        /// <summary>A flat arrow pointing along +Z, length <paramref name="length"/>, drawn from both sides.</summary>
        public static Mesh ArrowMesh(float length)
        {
            float w = length * .28f, head = length * .45f, hw = length * .42f, t = length * .06f;
            var outline = new[] { new Vector2(-w / 2, 0), new Vector2(w / 2, 0), new Vector2(w / 2, length - head), new Vector2(hw, length - head), new Vector2(0, length), new Vector2(-hw, length - head), new Vector2(-w / 2, length - head) };
            var v = new List<Vector3>();
            var tris = new List<int>();
            foreach (float y in new[] { t / 2, -t / 2 }) foreach (var p in outline) v.Add(new Vector3(p.x, y, p.y - length / 2));
            int n = outline.Length;
            int[] caps = { 0, 1, 2, 0, 2, 6, 3, 4, 5 };
            for (int i = 0; i < caps.Length; i += 3) { tris.AddRange(new[] { caps[i], caps[i + 2], caps[i + 1] }); tris.AddRange(new[] { n + caps[i], n + caps[i + 1], n + caps[i + 2] }); }
            for (int i = 0; i < n; i++) { int a = i, b = (i + 1) % n; tris.AddRange(new[] { a, b, n + b, a, n + b, n + a }); }
            var m = new Mesh { name = "Guidance arrow" };
            m.SetVertices(v); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private void Show(bool arrow, bool marker)
        {
            if (_arrow.activeSelf != arrow) _arrow.SetActive(arrow);
            if (_marker.activeSelf != marker) _marker.SetActive(marker);
            if (_labelCanvas.gameObject.activeSelf != (arrow || Line.Length > 0 && marker)) _labelCanvas.gameObject.SetActive(arrow || Line.Length > 0 && marker);
        }

        /// <summary>
        /// Quest test 28 Nov 2026: "I point at the patient and pull the trigger but nothing happens". The line hangs 0.8 m ahead and below the eyes, right where a ray down to the patient in bed
        /// passes, and a ray on a canvas does not select the entity behind it. The line only reads, so it takes no rays (the component kit gave it the controller raycasters of a menu).
        /// </summary>
        public static void NoRays(Canvas canvas)
        {
            foreach (var r in canvas.GetComponents<UnityEngine.EventSystems.BaseRaycaster>()) { if (Application.isPlaying) Destroy(r); else DestroyImmediate(r); }
            foreach (var g in canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(true)) g.raycastTarget = false;
            var group = canvas.GetComponent<CanvasGroup>(); if (group == null) group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false; group.interactable = false;
        }

        private void LateUpdate() => Step(Time.unscaledTime);

        /// <summary>Finds the target and places the arrow, marker and line (LateUpdate calls it; tests call it directly).</summary>
        public void Step(float time)
        {
            Build();
            Transform head = null;
            try { head = Head?.Invoke(); } catch (Exception) { }   // a head that no longer exists means no arrow, never an error every frame
            bool on = GameSettings.Current.guidanceArrow && ModeGate.PracticeAids && (Playing?.Invoke() ?? false) && head != null;
            string objective = on ? Objective?.Invoke() ?? "" : "";
            var hostNow = ProcSense.VR.Bridge.SimulationHost.Instance;
            var log = hostNow?.Session?.Log?.Entries;
            // the case's whole correct path when it has one (Quest test 27 Nov: a beginner has to be led through every step, not only the goals)
            string caseId = hostNow?.Session?.Case.Id ?? "";
            var path = on ? Paths?.For(caseId) : null;
            var pathStep = path != null ? TrainingPaths.Resolve(TrainingPaths.Next(path, log, out PathIndex), hostNow?.Session) : null;
            // something happening now (the heart rate past 130, an allergic reaction) comes before the recorded path: its response has a few minutes, the path can wait (QA 1 Dec 2026, SC-29)
            var urgent = path != null ? TrainingPaths.Urgent(hostNow?.Session, path) : null;
            if (urgent != null && urgent == pathStep) urgent = null;   // already the next step anyway
            if (urgent != null && pathStep != null && TrainingPaths.UrgentSecondsLeft > 120 && !TimePasses(pathStep, hostNow.Session)) urgent = null;   // the path gets there in time: keep its order (the fever call a few steps on)
            NextUrgent = urgent != null;
            if (urgent != null) pathStep = urgent;
            PathCount = path?.Count ?? 0;
            if (path != null && pathStep == null) objective = "";   // the whole path is done: only the submission is left
            if (string.IsNullOrEmpty(objective) && pathStep == null)
            {
                Target = null; TargetType = ""; NextEntryId = ""; NextParams = new Dictionary<string, string>();
                Line = on && path != null ? "Next · the patient: every step is done. Point at the patient and press “Submit patient to OT” in their window, or use the game menu." : "";
                StepText = Line.Length > 0 ? "every step is done. Press “Submit patient to OT” in the patient's window or on the game menu." : ""; NextVerb = ""; StandTab = StandTabId = StandButton = PlaceTabId = ""; NextAtStand = false; Place = new StepPlace();
                if (_label != null) _label.text = Line;
                Show(false, false);
                if (Line.Length > 0) { _labelCanvas.gameObject.SetActive(true); PlaceLine(head); }
                return;
            }
            if (Guide == null) { try { Guide = TrainingGuide.Load(ProcSense.VR.Content.UnityContentReader.ForThisPlatform()); } catch (Exception) { } }
            if (Catalogue == null) { try { Catalogue = InteractionCatalogue.Current; } catch (Exception) { } }
            var step = Guide?.Find(objective);
            TargetType = EntityFor(step, Catalogue) ?? "";
            // Quest test 27 Nov: one action at a time. The step's next action not yet done, and who carries that button.
            var next = TrainingBoardText.NextAction(Guide, objective, Catalogue, log, out int index, out int count);
            // the examination goals: the next region or check this case still hides, named on the form
            ProcSense.Core.Content.CaseFile file = null;
            try { if (hostNow?.Session != null && hostNow.Content != null) hostNow.Content.CaseFiles.TryGetValue(caseId, out file); } catch (Exception) { }
            var exam = TrainingBoardText.ExamNext(objective, file, Catalogue, log, out string choiceKey, out string choice);
            if (exam != null) { next = exam; index = count = 0; }
            string formWords = choice.Length > 0 ? "pick “" + TrainingBoardText.Words(choice) + "”" : "";
            // a case with no recorded path: the ASA grade the case expects, with its reason (SC-21 left the beginner at "fill in the form")
            if (exam == null && objective == "G-RISK-ASA" && file?.Risk?.Asa != null && next != null && next.Verb == "assess_risk")
            {
                var asa = file.Risk.Asa;
                choiceKey = "asa"; choice = asa.Min.ToString(System.Globalization.CultureInfo.InvariantCulture);
                formWords = "pick ASA grade “" + choice + "”" + (asa.Emergency ? " and tick “Emergency”" : "") + " (" + asa.Why.TrimEnd('.') + ")";
            }
            NextParams = new Dictionary<string, string>();
            if (choiceKey.Length > 0) NextParams[choiceKey] = choice;
            if (choiceKey == "asa" && file?.Risk?.Asa != null && file.Risk.Asa.Emergency) NextParams["emergency"] = "true";
            var pathButton = TrainingPaths.Button(pathStep, Catalogue);
            NextWait = false; NextBlocked = ""; NextWaitReason = "";
            if (pathButton != null)
            {
                next = pathButton; exam = null; index = count = 0;
                NextParams = new Dictionary<string, string>(pathStep.Params);
                formWords = TrainingPaths.FormWords(pathStep, pathButton, TestName);
                // Quest test 27 Nov: never show a button the engine would refuse now. A colleague answering the checklist item before it is a wait (pressing early counts as a skipped
                // item, twice stops the case); any other refusal is said in words.
                try
                {
                    var check = ProcSense.VR.Bridge.CheckCache.Check(hostNow.Session, new ProcSense.Core.Actions.SimAction(pathStep.Verb, "patient", ProcSense.Core.Actions.Channel.Vr, new Dictionary<string, string>(pathStep.Params)));
                    if (!check.Accepted)
                    {
                        NextWaitReason = check.Reason;
                        if (check.Reason == "ITEM_OUT_OF_ORDER" || check.Reason == "NOT_GIVEN" || check.Reason == "NOT_READY") NextWait = true;   // only time is missing
                        else NextBlocked = HintTexts.Readable(check.Reason);
                    }
                }
                catch (Exception) { }
            }
            NextChoiceKey = choiceKey; NextChoice = choice;
            var full = pathStep != null ? new Dictionary<string, string>(pathStep.Params) : next != null ? new Dictionary<string, string>(next.Params) : new Dictionary<string, string>();
            if (pathStep == null) foreach (var kv in NextParams) full[kv.Key] = kv.Value;
            NextVerb = pathStep != null ? pathStep.Verb : next?.Verb ?? "";
            NextActionParams = full;
            // Quest test 29 Nov 2026 (second round): "I want to move around and do the work where it happens". The stand screen keeps its own work (orders, samples, results, letting time pass);
            // everything else is done at the person or thing that carries it: walk there, pull the trigger on them, press the lit button in their window (StepPlace).
            var place = NextVerb.Length > 0 ? StepPlace.For(NextVerb, full, Catalogue, SafeLayout(), StepPlace.Present, StepPlace.WardBoardPresent) : new StepPlace();
            Place = place;
            NextAtStand = place.Where == StepPlace.Kind.Stand;
            PlaceTabId = place.TabId;
            NextEntryId = place.Entry?.Id ?? next?.Id ?? "";
            StandTabId = NextAtStand ? place.Tab?.Id ?? "" : ""; StandTab = NextAtStand ? place.Tab?.Label ?? "" : "";
            StandButton = place.Button.Length > 0 ? place.Button : next != null ? CleanLabel(next.Label) : "";
            Target = place.Where == StepPlace.Kind.Entity ? Nearest(place.EntityTypes, head.position) : null;
            TargetType = Target != null ? Target.EntityType : place.Where == StepPlace.Kind.Entity ? place.EntityTypes[0] : TargetType;
            bool panelOpen = Target != null && ContextPanel.Open != null && ContextPanel.Open.Entity != null && ContextPanel.Open.Entity.EntityType == TargetType;
            string room = Target != null ? RoomWords(Target.gameObject.scene.name) : "";
            string what = TrainingBoardText.Instruction(Guide, objective, step != null ? step.Label : objective);   // what to DO, not the outcome (play test 27 Nov)
            if (place.Where != StepPlace.Kind.None || next != null)
            {
                string label = "“" + StandButton + "”";
                string press = place.Where == StepPlace.Kind.Entity
                    ? (panelOpen ? "in " + Possessive(TargetType) + " window press " : "go to " + Who(TargetType) + room + ", point at " + (TargetType == "patient" || IsPerson(TargetType) ? "them" : "it") + " and pull the trigger, then press ") + label
                    : place.Where == StepPlace.Kind.WardBoard
                    ? "walk to the ward checklist board on the wall and press " + label
                    : (StandTab.Length > 0 ? "on the stand screen open the “" + StandTab + "” tab and press " : "on the stand screen press ") + label;
                string detail = exam != null || pathButton != null || next == null ? "" : TrainingBoardText.Detail(Guide, objective, next, Catalogue);
                string fill = place.HasForm ? (formWords.Length > 0 ? ", on the form " + formWords + ", then press “Send”" : ", fill in the form and press “Send”") : "";
                if (NextVerb == "time_skip") fill = ", type " + (full.TryGetValue("minutes", out var m) ? m : "the") + " minutes and press “Send” (time passes while results come back)";
                what = (NextUrgent ? "urgent, before step " + PathIndex + ": " + UrgentWhy + " - " : pathButton != null ? "step " + PathIndex + " of " + PathCount + ": " : count > 1 ? "action " + index + " of " + count + ": " : "")
                       + press + fill + (detail.Length > 0 ? " (" + detail + ")" : "") + ".";
                if (NextWait)
                {
                    string prefix = pathButton != null ? "step " + PathIndex + " of " + PathCount + ": " : "";
                    what = prefix + (NextWaitReason == "NOT_GIVEN"
                            ? "wait: the nurse is giving the medicine. Then press " + label + ". (To wait less: stand screen, “Treat” tab, “Let time pass”.)"
                            : NextWaitReason == "NOT_READY"
                            ? "wait: the result is not back yet. On the stand screen open the “Treat” tab and press “Let time pass”, then press " + label + "."
                            : "wait a moment and press nothing: " + Who(TargetType) + " is answering the checklist item before " + label + ".");
                }
                else if (NextBlocked.Length > 0) what += " (Not yet: " + NextBlocked + ")";
            }
            StepText = what;
            var tablet = FindAnyObjectByType<ProcSense.VR.Views.TabletView>();
            var board = place.Where == StepPlace.Kind.WardBoard ? FindAnyObjectByType<ProcSense.VR.UI.Checklist.WardChecklistPanel>() : null;
            TargetPoint = place.Where == StepPlace.Kind.Entity && Target != null ? Target.PanelAnchor
                        : board != null ? board.transform
                        : tablet != null ? tablet.transform : null;
            string where = place.Where == StepPlace.Kind.Entity ? Who(TargetType) : place.WhereWords(Who);
            if (where.Length == 0) where = "the stand screen";
            Line = "Next · " + where + ": " + what;
            _label.text = Line;
            if (TargetPoint == null) { Show(false, false); _labelCanvas.gameObject.SetActive(what.Length > 0); PlaceLine(head); return; }
            var to = TargetPoint.position;
            float distance = Vector3.ProjectOnPlane(to - head.position, Vector3.up).magnitude;
            bool arrived = distance < ArriveMetres || panelOpen;
            Show(!arrived, true);
            _marker.transform.position = to + Vector3.up * (MarkerAbove + Mathf.Sin(time * 3f) * .04f);
            _marker.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.ProjectOnPlane(head.position - to, Vector3.up).normalized + Vector3.forward * 1e-3f);
            if (!arrived)
            {
                var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                fwd.Normalize();
                var at = head.position + fwd * AheadMetres + Vector3.down * BelowEyes;
                var dir = Vector3.ProjectOnPlane(to - at, Vector3.up);
                _arrow.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir.sqrMagnitude < 1e-4f ? fwd : dir.normalized, Vector3.up));
            }
            PlaceLine(head);
        }

        private void PlaceLine(Transform head)
        {
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            _labelCanvas.transform.SetPositionAndRotation(head.position + fwd * AheadMetres + Vector3.down * (BelowEyes + .12f), Quaternion.LookRotation(fwd, Vector3.up));
        }
    }
}
