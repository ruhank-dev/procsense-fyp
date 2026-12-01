using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.Core;
using ProcSense.Core.Actions;
using ProcSense.VR.ActionEmitters;
using ProcSense.VR.Bridge;
using ProcSense.VR.Settings;
using ProcSense.VR.UI.Kit;
using ProcSense.VR.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProcSense.VR.Interaction
{
    /// <summary>A contextual-panel button: the gateway tags its actions as menu actions (P3-SES-04); the request itself is the tablet's (same verb, parameters and target).</summary>
    public sealed class ContextButtonEmitter : ActionEmitter
    {
        protected override ActionSource Source => ActionSource.Menu;
    }

    /// <summary>
    /// P3-CTX-05: where a contextual panel goes. Beside the entity's anchor (0.15 m to the side facing the player), turned to the player, its height clamped to 1.1-1.6 m and its distance from the
    /// player's head to 0.6-1.2 m, and pulled in front of any wall between the head and that point. Pure, so the placement sweep can test it without a headset.
    /// </summary>
    public static class PanelPlacement
    {
        public const float Beside = .15f, MinHeight = 1.1f, MaxHeight = 1.6f, MinDistance = .6f, MaxDistance = 1.2f, WallGap = .05f, FollowAfter = 1.5f, CloseBeyond = 3f;

        /// <param name="wall">Distance along a ray from the head to the first wall, or null when nothing is hit (Physics.Raycast in the game).</param>
        public static (Vector3 position, Quaternion rotation) Place(Vector3 anchor, Vector3 head, Func<Vector3, Vector3, float, float?> wall = null)
        {
            var toAnchor = Vector3.ProjectOnPlane(anchor - head, Vector3.up);
            if (toAnchor.sqrMagnitude < 1e-4f) toAnchor = Vector3.forward;
            var dir = toAnchor.normalized;
            var side = Vector3.Cross(Vector3.up, dir);                                        // the player's right as they face the entity
            var p = anchor + side * Beside;
            p.y = Mathf.Clamp(p.y, MinHeight, MaxHeight);
            var flat = Vector3.ProjectOnPlane(p - head, Vector3.up);
            float d = Mathf.Clamp(flat.magnitude, MinDistance, MaxDistance);
            if (flat.sqrMagnitude < 1e-4f) flat = dir;
            p = new Vector3(head.x, p.y, head.z) + flat.normalized * d;
            var ray = p - head;
            float? hit = wall?.Invoke(head, ray.normalized, ray.magnitude);
            if (hit.HasValue && hit.Value < ray.magnitude) p = head + ray.normalized * Mathf.Max(.2f, hit.Value - WallGap);
            var face = Vector3.ProjectOnPlane(p - head, Vector3.up);
            return (p, Quaternion.LookRotation(face.sqrMagnitude < 1e-4f ? dir : face.normalized, Vector3.up));
        }

        public static float? PhysicsWall(Vector3 from, Vector3 dir, float max) =>
            Physics.Raycast(from, dir, out var h, max, ~0, QueryTriggerInteraction.Ignore) ? h.distance : (float?)null;

        /// <summary>The panel's size in metres (the canvas is 640 x 860 at 0.9 mm a pixel).</summary>
        public static Vector2 WorldSize = new Vector2(.58f, .77f);

        /// <summary>
        /// Quest test 27 Nov: at the bedside the panel stood inside the patient and the bed, and the controller ray hit the patient before the lower buttons (clicking the patient closes the
        /// panel, so a press "did nothing"). The panel now stands between the eyes and the entity, at eye-to-chest height, and a spot is used only when the whole panel is clear of every
        /// collider and nothing stands between the eyes and it. Candidates go from the comfortable spot towards the eyes, then to either side, then higher; the nearest clear one wins, and
        /// <see cref="Place"/>'s spot is kept only if none is clear. <paramref name="blocked"/> tests a panel at a position and rotation (physics in the game, anything in tests).
        /// </summary>
        public static (Vector3 position, Quaternion rotation) PlaceClear(Vector3 anchor, Vector3 head, Func<Vector3, Quaternion, bool> blocked)
        {
            var toAnchor = Vector3.ProjectOnPlane(anchor - head, Vector3.up);
            if (toAnchor.sqrMagnitude < 1e-4f) toAnchor = Vector3.forward;
            var dir = toAnchor.normalized;
            var side = Vector3.Cross(Vector3.up, dir);
            float baseHeight = Mathf.Clamp(head.y - .12f, MinHeight + .1f, MaxHeight);
            foreach (float up in new[] { 0f, .12f, .24f })
                foreach (float d in new[] { .8f, .7f, .6f, .5f })
                    foreach (float s in new[] { .15f, -.15f, .35f, -.35f, 0f })
                    {
                        var p = new Vector3(head.x, baseHeight + up, head.z) + dir * d + side * s;
                        var face = Vector3.ProjectOnPlane(p - head, Vector3.up);
                        var rot = Quaternion.LookRotation(face.sqrMagnitude < 1e-4f ? dir : face.normalized, Vector3.up);
                        if (blocked == null || !blocked(p, rot)) return (p, rot);
                    }
            return Place(anchor, head, PhysicsWall);
        }

        /// <summary>
        /// QA run 1 Dec 2026: the patient's window opened behind the stand screen, whose tab buttons then took the clicks meant for it. True when another panel (a world-space canvas that
        /// takes the controller ray) stands between the eyes and the panel's centre or corners at this spot.
        /// </summary>
        public static Func<Vector3, Quaternion, bool> CanvasBlocked(Vector3 head, Transform self) => (p, rot) =>
        {
            var half = new Vector3(WorldSize.x / 2f, WorldSize.y / 2f, 0f);
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas || !c.enabled || !c.gameObject.activeInHierarchy || c.renderMode != RenderMode.WorldSpace) continue;
                if (self != null && c.transform.IsChildOf(self)) continue;
                if (c.GetComponent<UnityEngine.EventSystems.BaseRaycaster>() == null) continue;   // read-only panels (the guidance line) take no rays
                var plane = new Plane(c.transform.forward, c.transform.position);
                var rect = ((RectTransform)c.transform).rect;
                foreach (var corner in new[] { Vector3.zero, new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(-1, 1, 0), new Vector3(1, 1, 0) })
                {
                    var point = p + rot * Vector3.Scale(corner, half * .9f);
                    var ray = new Ray(head, (point - head).normalized);
                    if (!plane.Raycast(ray, out float d) || d >= Vector3.Distance(head, point) - .02f) continue;
                    var local = c.transform.InverseTransformPoint(ray.GetPoint(d));
                    if (rect.Contains(new Vector2(local.x, local.y))) return true;
                }
            }
            return false;
        };

        /// <summary>True when a panel at this spot would touch a collider, or a collider stands between the eyes and its centre or corners (the game's test for <see cref="PlaceClear"/>).</summary>
        public static Func<Vector3, Quaternion, bool> PhysicsBlocked(Vector3 head) => (p, rot) =>
        {
            var half = new Vector3(WorldSize.x / 2f, WorldSize.y / 2f, .03f);
            if (Physics.CheckBox(p, half, rot, ~0, QueryTriggerInteraction.Ignore)) return true;
            foreach (var corner in new[] { Vector3.zero, new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(-1, 1, 0), new Vector3(1, 1, 0), new Vector3(0, -1, 0) })
            {
                var point = p + rot * Vector3.Scale(corner, new Vector3(half.x * .9f, half.y * .9f, 0f));
                var ray = point - head;
                if (Physics.Raycast(head, ray.normalized, ray.magnitude, ~0, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        };
    }

    /// <summary>One action row as the panel shows it.</summary>
    public sealed class ContextRow
    {
        public CatalogueEntry Entry;
        public bool Available = true;
        public string Reason = "";
        public Button Button;
    }

    /// <summary>
    /// The contextual panel (P3-CTX-04): a glass card beside the entity the player selected, with its name and role, its groups as a segmented choice, and its actions with icons. In training the
    /// availability comes from the engine's Check (greyed, with the reason in words); in the examination nothing is greyed and no reason is given (P3-EXM-07: the order is not revealed). An action
    /// that needs parameters opens the tablet's own form; one flagged "confirm" asks first. Every action goes through the same emitter path as the tablet, tagged as a menu action.
    /// In voice mode (P3-VOX-03/04) the panel is a reference card instead: "You can ask…" with the catalogue's voice examples, and no action buttons except the exceptions (Submit patient to OT).
    /// For the patient a large Submit patient to OT button (P3-EXM-04) opens a confirmation and then submits through the game flow, once.
    /// </summary>
    public sealed class ContextPanel : MonoBehaviour
    {
        public const float Width = 640, Height = 860, Distance = .9f;   // 860: six rows, "More" and the patient's Submit button without overlapping (Quest test 29 Nov 2026, second round)
        public const int PerPage = 6;

        public static ContextPanel Open { get; private set; }

        public Interactable Entity { get; private set; }
        public int Group { get; private set; }
        public int Page { get; private set; }
        public bool ReferenceCard => InteractionMode.Voice;
        public IReadOnlyList<ContextRow> Rows => _rows;
        public IReadOnlyList<string> Examples => _examples;
        public Button SubmitButton { get; private set; }
        public KitDialog Confirmation { get; private set; }
        public string Status => _status != null ? _status.text : "";
        public Vector3 OpenedFrom { get; private set; }

        /// <summary>The game flow that submits the patient (MenuFlowInstaller's; tests set it).</summary>
        public static Func<ProcSense.VR.Flow.MenuFlow> FlowSource = () => FindAnyObjectByType<ProcSense.VR.Flow.MenuFlowInstaller>()?.Flow;
        /// <summary>The running session's host, whose engine Check greys the rows (the app's host unless set; tests set their own).</summary>
        public static Func<SimulationHost> HostSource = () => SimulationHost.Instance;
        /// <summary>The player's eyes (the main camera unless set).</summary>
        public static Func<Transform> HeadSource = () => Camera.main != null ? Camera.main.transform : null;

        private Canvas _canvas;
        private RectTransform _body;
        private TMP_Text _status;
        private readonly List<ContextRow> _rows = new List<ContextRow>();
        private readonly List<string> _examples = new List<string>();
        private InteractionCatalogue _catalogue;

        /// <summary>Opens the panel for an entity, replacing any open one; the same entity again closes it (the second trigger).</summary>
        public static ContextPanel Toggle(Interactable entity, InteractionCatalogue catalogue = null)
        {
            if (Open != null && Open.Entity == entity) { Open.Close(); return null; }
            if (Open != null) Open.Close();
            if (entity == null) return null;
            var go = new GameObject("Contextual panel " + entity.EntityType);
            var p = go.AddComponent<ContextPanel>();
            p._catalogue = catalogue ?? InteractionCatalogue.Current;
            p.Entity = entity;
            Open = p;
            p.Build();
            p.HideMenus();
            p.Place();
            go.AddComponent<ProcSense.VR.UI.Kit.PanelGrab>();   // the grip moves it (Quest test 28 Nov)
            p.React(ProcSense.VR.Views.CharacterReactions.State.Addressed, 3f);   // the person turns to the trainee (P3-ANI-04)
            return p;
        }

        public void Close()
        {
            if (Open == this) Open = null;
            if (this != null) Destroy(gameObject);
        }

        private void OnDestroy() { if (Open == this) Open = null; SimFeedback.Default.Raised -= OnFeedback; ShowMenusAgain(); }

        // QA run 1 Dec 2026: the game menu card and the hint panel follow the trainee into each room and stood in front of the anaesthetist's window, over its Send button. While a
        // person's window is open they step aside (their canvases are hidden) and come back when it closes; the patient's window has its own Submit button.
        private readonly List<Canvas> _menusHidden = new List<Canvas>();

        private void HideMenus()
        {
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.enabled && (c.GetComponentInParent<ProcSense.VR.Flow.FlowPanel>() != null || c.GetComponentInParent<ProcSense.VR.Flow.HintPanel>() != null))
                { c.enabled = false; _menusHidden.Add(c); }
        }

        private void ShowMenusAgain()
        {
            foreach (var c in _menusHidden) if (c != null) c.enabled = true;
            _menusHidden.Clear();
        }

        // ------------------------------------------------------------- what this window offers (Quest test 29 Nov 2026, second round)

        /// <summary>The row the training guidance lit (amber) when it was last drawn, or null.</summary>
        public ContextRow Guided { get; private set; }

        /// <summary>The open form, or null.</summary>
        public ActionForm Form => _form;
        private ActionForm _form;
        private ContextButtonEmitter _formSend;

        /// <summary>An entry this window offers: not the stand screen's own work (orders, samples, results, letting time pass are done there).</summary>
        public static bool Offers(CatalogueEntry e) => e != null && !StepPlace.StandTabs.Contains(e.Tab);

        private List<string> Ids(CatalogueGroup g) => g.Entries.Where(id => _catalogue.Entries.TryGetValue(id, out var e) && Offers(e)).ToList();
        private List<CatalogueGroup> Groups(CatalogueEntity entity) => entity.Groups.Where(g => Ids(g).Count > 0).ToList();

        /// <summary>The tablet form (content/ui/tablet.json) that makes this entry: the entry's tab, its verb, a form whose fixed parameters agree.</summary>
        public static ProcSense.VR.UI.Tablet.TabletEntry FormFor(CatalogueEntry e)
        {
            var layout = ProcSense.VR.Views.TabletView.Layout;
            bool Fits(ProcSense.VR.UI.Tablet.TabletEntry x) => x.IsForm && x.Verb == e.Verb && x.Params.All(kv => e.Params.TryGetValue(kv.Key, out var v) && v == kv.Value);
            return layout.Tabs.Where(t => t.Id == e.Tab).SelectMany(t => t.Entries).FirstOrDefault(Fits) ?? layout.Entries.FirstOrDefault(Fits);
        }

        /// <summary>Opens the entry's form inside this window (it used to open on the stand screen).</summary>
        public ActionForm OpenForm(CatalogueEntry e)
        {
            var form = FormFor(e);
            if (form == null) { Say("This form is not available here.", true); return null; }
            CloseForm(false);
            _formEntry = e;
            _form = new ActionForm(form, _body, 112 + 56, Height - 56 - 80, Width, () => SendForm(), () => CloseForm(true));
            Redraw();
            return _form;
        }

        private CatalogueEntry _formEntry;

        public void CloseForm(bool redraw)
        {
            _form?.Destroy();
            _form = null; _formEntry = null;
            if (redraw && _body != null) Redraw();
        }

        private void DrawForm()
        {
            Kit.Text(_body, "Form title", _form.Entry.Label, new Vector2(24, 112), new Vector2(Width - 48, 48), TextStyle.Heading);
            // the form's own rows stay (built once); the body's other children were cleared
        }

        /// <summary>Sends the open form through this window's menu emitter, then shows the rows again.</summary>
        public ActionOutcome SendForm()
        {
            if (_form == null) return null;
            if (_formSend == null) _formSend = gameObject.AddComponent<ContextButtonEmitter>();
            _formSend.ConfigureParams(_form.Entry.Verb, _form.Params());
            float debounce = _formSend.DebounceSeconds;
            ActionOutcome outcome;
            try { _formSend.DebounceSeconds = 0f; outcome = _formSend.Fire(); }
            finally { _formSend.DebounceSeconds = debounce; }
            CloseForm(true);
            if (outcome != null)
            {
                React(outcome.Accepted ? ProcSense.VR.Views.CharacterReactions.State.Acknowledge : ProcSense.VR.Views.CharacterReactions.State.Refuse);
                Say(outcome.Accepted ? "" : ModeGate.PracticeAids ? HintTexts.Readable(outcome.RejectReason) : "Not now.", !outcome.Accepted);
            }
            return outcome;
        }

        /// <summary>
        /// Makes this action from this window as a trainee would (the QA run, tests): its row, or its form filled with these values and sent. Null when the window does not offer it.
        /// </summary>
        public ActionOutcome PressAction(string verb, IReadOnlyDictionary<string, string> p)
        {
            var e = StepPlace.EntryFor(verb, p, _catalogue);
            if (e == null || !Offers(e) || !_catalogue.EntriesOf(Entity.EntityType).Contains(e)) return null;
            if (e.HasForm)
            {
                var form = OpenForm(e);
                if (form == null) return null;
                form.Set(p);
                return SendForm();
            }
            if (_formSend == null) _formSend = gameObject.AddComponent<ContextButtonEmitter>();
            _formSend.ConfigureParams(e.Verb, e.Params);
            float debounce = _formSend.DebounceSeconds;
            try { _formSend.DebounceSeconds = 0f; return _formSend.Fire(); }
            finally { _formSend.DebounceSeconds = debounce; if (this != null && Open == this) Redraw(); }
        }

        // Play test 27 Nov: a greyed action stayed greyed after its prerequisite was done another way (the physical wristband, the tablet, voice). Any accepted action anywhere
        // redraws the open panel once, on the next frame (several actions in one frame make one redraw).
        private bool _redrawQueued;
        private void OnEnable() => SimFeedback.Default.Raised += OnFeedback;
        private void OnDisable() => SimFeedback.Default.Raised -= OnFeedback;
        private void OnFeedback(SimFeedbackEvent e) { if (e.Kind == FeedbackKind.ActionAccepted) _redrawQueued = true; }

        public void Place()
        {
            var head = HeadSource?.Invoke();
            if (head == null || Entity == null) return;
            var (pos, rot) = Application.isPlaying
                ? PanelPlacement.PlaceClear(Entity.PanelAnchor.position, head.position, Blocked(head.position))
                : PanelPlacement.Place(Entity.PanelAnchor.position, head.position);
            transform.SetPositionAndRotation(pos, rot);
            OpenedFrom = head.position;
            _openedAt = Vector3.ProjectOnPlane(Entity.PanelAnchor.position - head.position, Vector3.up).magnitude;
        }

        private string _followed = "";

        /// <summary>Shows the group and page that hold this entry; false when this window does not list it.</summary>
        public bool MoveTo(string entryId)
        {
            var entity = _catalogue != null && Entity != null && _catalogue.Entities.TryGetValue(Entity.EntityType, out var e) ? e : null;
            if (entity == null || string.IsNullOrEmpty(entryId)) return false;
            var groups = Groups(entity);
            for (int g = 0; g < groups.Count; g++)
            {
                int at = Ids(groups[g]).IndexOf(entryId);
                if (at >= 0) { Group = g; Page = at / PerPage; return true; }
            }
            return false;
        }

        /// <summary>Training: when the guidance moves on to another button of this window, the window turns to it and lights it (Quest test 29 Nov 2026, second round).</summary>
        public void FollowGuidance()
        {
            if (!ModeGate.PracticeAids || _form != null || _body == null) return;
            string want = ProcSense.VR.UI.Training.GuidanceArrow.NextEntryId;
            if (want == _followed) return;
            _followed = want;
            MoveTo(want);
            Redraw();
        }

        private Func<Vector3, Quaternion, bool> Blocked(Vector3 head)
        {
            var physics = PanelPlacement.PhysicsBlocked(head);
            var panels = PanelPlacement.CanvasBlocked(head, transform);
            return (p, r) => physics(p, r) || panels(p, r);
        }

        private void Update()
        {
            FollowGuidance();
            if (_redrawQueued && _body != null) { _redrawQueued = false; Redraw(); }
            if (Entity == null || !Entity.isActiveAndEnabled) { Close(); return; }   // the entity left (another room, the patient taken to CT)
            var head = HeadSource?.Invoke();
            if (head == null) return;
            // Quest test 23 Nov: a panel that followed the trainee into other rooms. It belongs to its entity: walking away from it, or through a wall from it, closes it.
            // Quest test 30 Nov 2026 ("I point at the doctor and nothing pops up"): a person more than 3 m away opened their window and it closed on the next frame. The window now closes
            // when the trainee walks away from where they opened it (or ends up far from the person beyond how far they were when they opened it).
            if (WalkedAway(head.position, OpenedFrom, Entity.PanelAnchor.position, _openedAt)) { Close(); return; }
            // Quest test 28 Nov: "don't let the menus move with me": the panel stays beside its entity (or where the trainee put it with the grip); walking off closes it.
        }

        /// <summary>True when the trainee has walked away from the entity (more than <see cref="PanelPlacement.CloseBeyond"/> metres on the floor; leaving the room always is).</summary>
        public static bool TooFar(Vector3 head, Vector3 anchor) => Vector3.ProjectOnPlane(anchor - head, Vector3.up).magnitude > PanelPlacement.CloseBeyond;

        /// <summary>True when the trainee has walked more than 2.5 m from where they opened the window, or is now more than 2 m further from the person than they were then.</summary>
        public static bool WalkedAway(Vector3 head, Vector3 openedFrom, Vector3 anchor, float openedAt)
        {
            float moved = Vector3.ProjectOnPlane(head - openedFrom, Vector3.up).magnitude;
            float now = Vector3.ProjectOnPlane(anchor - head, Vector3.up).magnitude;
            return moved > 2.5f || now > Mathf.Max(PanelPlacement.CloseBeyond, openedAt + 2f);
        }

        private float _openedAt;

        private void Build()
        {
            _canvas = Kit.Canvas("Contextual panel", transform, new Vector2(Width, Height), Distance);
            var t = _canvas.transform;
            Kit.Panel(t, "Background", Vector2.zero, new Vector2(Width, Height));
            var entity = _catalogue.Entities.TryGetValue(Entity.EntityType, out var e) ? e : null;
            Kit.Header(t, entity != null ? entity.Label : Entity.name, ReferenceCard ? "You can ask by voice" : "Say or choose what to do", new Vector2(24, 20), Width - 48 - 80, null);   // leaves room for the close button
            Kit.Button(t, null, new Vector2(Width - 24 - 64, 20), new Vector2(64, 64), ButtonKind.Icon, UiIcons.Cancel, Close).name = "Button Close";
            var go = new GameObject("Body", typeof(RectTransform));
            go.transform.SetParent(t, false);
            _body = (RectTransform)go.transform;
            _body.anchorMin = _body.anchorMax = _body.pivot = new Vector2(0, 1);
            _body.anchoredPosition = Vector2.zero;
            _body.sizeDelta = new Vector2(Width, Height);
            _status = Kit.Text(t, "Status", "", new Vector2(24, Height - 56), new Vector2(Width - 48, 40), TextStyle.Caption, UiTheme.Current.HintText);
            // training: open on the group and page that hold the action the guidance asks for next
            _followed = ModeGate.PracticeAids ? ProcSense.VR.UI.Training.GuidanceArrow.NextEntryId : "";
            MoveTo(_followed);
            Redraw();
        }

        public void ShowGroup(int group) { Group = group; Page = 0; Redraw(); }
        public void NextPage() { Page++; Redraw(); }

        /// <summary>Redraws the body: the reference card in voice mode, else the chosen group's rows with their availability.</summary>
        public void Redraw()
        {
            for (int i = _body.childCount - 1; i >= 0; i--) { var c = _body.GetChild(i).gameObject; if (_form != null && c.name.StartsWith("Form - ")) continue; DestroyImmediate(c); }
            _rows.Clear(); _examples.Clear(); SubmitButton = null; Guided = null;
            var entity = _catalogue.Entities.TryGetValue(Entity.EntityType, out var e) ? e : null;
            float y = 112;
            if (ReferenceCard) y = DrawReference(y);
            else if (_form != null) { DrawForm(); return; }
            else if (entity != null && Groups(entity).Count > 0)
            {
                var groups = Groups(entity);
                Group = Mathf.Clamp(Group, 0, groups.Count - 1);
                if (groups.Count > 1) { Kit.Segmented(_body, groups.Select(g => g.Label).ToArray(), new Vector2(24, y), new Vector2(Width - 48, 64), Group, ShowGroup); y += 80; }
                var ids = Ids(groups[Group]);
                int pages = Mathf.Max(1, (ids.Count + PerPage - 1) / PerPage);
                Page = ((Page % pages) + pages) % pages;
                foreach (var id in ids.Skip(Page * PerPage).Take(PerPage)) { _rows.Add(Row(_catalogue.Entries[id], y)); y += 72; }
                if (pages > 1) { Kit.Button(_body, "More (" + (Page + 1) + " of " + pages + ")", new Vector2(24, y), new Vector2(Width - 48, 56), ButtonKind.Secondary, null, NextPage).name = "Button More"; y += 64; }
            }
            else if (entity != null) Kit.Text(_body, "Elsewhere", "What is done here (orders, samples, results) is on the stand screen.", new Vector2(24, y), new Vector2(Width - 48, 120), TextStyle.Body, UiTheme.Current.TextSecondary);
            if (Entity.EntityType == "patient" && _form == null) DrawSubmit();
        }

        private float DrawReference(float y)
        {
            var t = UiTheme.Current;
            foreach (var entry in _catalogue.EntriesOf(Entity.EntityType).Where(x => x.Spoken))
                foreach (var ex in entry.VoiceExamples.Take(1)) if (!_examples.Contains(ex)) _examples.Add(ex);
            if (_catalogue.VoiceExamples.TryGetValue(Entity.EntityType, out var more)) foreach (var ex in more) if (!_examples.Contains(ex)) _examples.Add(ex);   // P3-VOX-04: the staff's ways to be spoken to
            var name = Entity.VoiceName;
            var lines = _examples.Take(7).Select(x => "“" + (Entity.EntityType == "patient" || AddresseeTarget.Named(x) != null || x.Contains(",") ? x : Cap(name) + ", " + Lower(x)) + "”");
            Kit.Text(_body, "Ask", "You can ask…", new Vector2(24, y), new Vector2(Width - 48, 36), TextStyle.Heading);
            string body = _examples.Count > 0 ? string.Join("\n", lines)
                : "Nothing here can be started by voice yet. You can still talk to " + (AddresseeTarget.RouteName(Entity.EntityType) != null ? "them" : "the team") + "; to act on it, switch to menu mode in Settings.";
            Kit.Text(_body, "Examples", body, new Vector2(24, y + 44), new Vector2(Width - 48, 330), TextStyle.Body, t.TextSecondary);
            return y + 380;
        }

        private static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        private static string Lower(string s) => string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

        private ContextRow Row(CatalogueEntry entry, float y)
        {
            var row = new ContextRow { Entry = entry };
            var host = HostSource?.Invoke();
            if (!entry.HasForm && ModeGate.PracticeAids && host != null && host.Session != null)
            {
                try
                {
                    var check = ProcSense.VR.Bridge.CheckCache.Check(host.Session, new SimAction(entry.Verb, "patient", Channel.Vr, new Dictionary<string, string>(entry.Params)));
                    row.Available = check.Accepted;
                    row.Reason = check.Accepted ? "" : HintTexts.Readable(check.Reason);
                }
                catch (InvalidOperationException) { }   // no checker in this session: leave it available, the engine still decides on press
            }
            string icon = UiIcons.Names.Contains(entry.Icon) ? entry.Icon : null;
            string label = entry.Label + (entry.HasForm ? " …" : "") + (row.Available || string.IsNullOrEmpty(row.Reason) ? "" : "\n<size=16>" + row.Reason + "</size>");
            // training: the action the guidance asks for next stands out (Quest test 27 Nov: step by step)
            bool next = ModeGate.PracticeAids && entry.Id == ProcSense.VR.UI.Training.GuidanceArrow.NextEntryId;
            if (next) label = "<b>NEXT:</b> " + label;   // "▶" is not in the menu font: the Quest showed an empty box (simulator test 28 Nov)
            row.Button = Kit.Button(_body, label, new Vector2(24, y), new Vector2(Width - 48, 64), next ? ButtonKind.Primary : ButtonKind.Secondary, icon, () => Press(row));
            if (next && row.Button.targetGraphic is GlassPanel glass) { glass.color = ProcSense.VR.Views.TabletView.GuideColor; Guided = row; }   // the same amber as the stand screen (Quest test 29 Nov)
            row.Button.name = "Button " + entry.Id;
            row.Button.interactable = row.Available;
            if (!entry.HasForm) row.Button.gameObject.AddComponent<ContextButtonEmitter>().ConfigureParams(entry.Verb, entry.Params);
            return row;
        }

        /// <summary>Presses a row as the trainee would: a form opens the tablet's form; a confirm entry asks first; otherwise the action is sent at once.</summary>
        public void Press(ContextRow row)
        {
            if (row == null || !row.Available) return;
            if (row.Entry.HasForm) { OpenForm(row.Entry); return; }
            if (row.Entry.Confirm) { Ask(row.Entry.Label + "?", "This cannot be undone.", () => Send(row)); return; }
            Send(row);
        }

        private void Send(ContextRow row)
        {
            var emitter = row.Button != null ? row.Button.GetComponent<ContextButtonEmitter>() : null;
            var outcome = emitter != null ? emitter.Fire() : null;
            if (outcome == null) return;
            React(outcome.Accepted ? ProcSense.VR.Views.CharacterReactions.State.Acknowledge : ProcSense.VR.Views.CharacterReactions.State.Refuse);   // P3-CTX-06 / P3-ANI-04
            if (outcome.Accepted) { Say("", false); if (row.Button != null) KitFeedback.Draw(KitFeedback.Tick(row.Button.transform, new Vector2(Width - 48 - 56, 12), 40)); }
            else
            {
                Say(ModeGate.PracticeAids ? HintTexts.Readable(outcome.RejectReason) : "Not now.", true);
                if (row.Button != null) KitFeedback.Error((RectTransform)row.Button.transform, _status);
            }
            if (this != null && Open == this) Invoke(nameof(Redraw), 0f);
        }

        /// <summary>A visible reaction of the person this panel is for (nothing for equipment and records).</summary>
        public void React(ProcSense.VR.Views.CharacterReactions.State state, float seconds = 2f)
        {
            if (Entity == null || AddresseeTarget.RouteName(Entity.EntityType) == null && Entity.EntityType != "porter" && Entity.EntityType != "doctor" && Entity.EntityType != "theatre_team") return;
            ProcSense.VR.Views.CharacterReactions.For(Entity)?.Trigger(state, seconds);
        }

        private void Say(string text, bool error)
        {
            if (_status == null) return;
            _status.text = text;
            _status.color = error ? UiTheme.Current.DangerText : UiTheme.Current.HintText;
        }

        private void Ask(string title, string body, Action yes, bool danger = false)
        {
            if (Confirmation != null) Destroy(Confirmation.gameObject);
            Confirmation = Kit.Dialog(_canvas.transform, title, body, danger ? "Submit" : "Yes", "Cancel", new Vector2(0, 200), danger, yes, null, Width);
            Confirmation.Open();
        }

        // ------------------------------------------------------------- P3-EXM-04

        private void DrawSubmit()
        {
            var flow = FlowSource?.Invoke();
            if (flow == null || flow.Phase != ProcSense.VR.Flow.MenuPhase.Playing) return;
            SubmitButton = Kit.Button(_body, "Submit patient to OT", new Vector2(24, Height - 56 - 96), new Vector2(Width - 48, 88), ButtonKind.Danger, UiIcons.Submit, PressSubmit);
            SubmitButton.name = "Button Submit patient to OT";
        }

        /// <summary>The big button: a confirmation, then one submission through the game flow (which arms and confirms its own submit); a second confirmation finds the case closed.</summary>
        public void PressSubmit()
        {
            Ask("Submit the patient to theatre?", "The case closes and the results are shown. You cannot change anything afterwards.", () =>
            {
                var flow = FlowSource?.Invoke();
                if (flow == null || flow.Phase != ProcSense.VR.Flow.MenuPhase.Playing) return;   // already submitted: nothing happens
                if (!flow.SubmitArmed) flow.Submit();
                var outcome = flow.Submit();
                if (outcome != null && outcome.Accepted) Close();
                else Say(flow.Message, true);
            }, true);
        }
    }
}
