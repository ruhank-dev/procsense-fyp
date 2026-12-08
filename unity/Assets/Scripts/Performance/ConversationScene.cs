using System.Collections.Generic;
using System.Linq;
using ProcSense.Core.Actions;
using ProcSense.VR.Bridge;
using ProcSense.VR.Interaction;
using ProcSense.VR.Settings;
using ProcSense.VR.UI.Kit;
using ProcSense.VR.UI.Theme;
using TMPro;
using UnityEngine;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// A conversation with a character as a cinematic scene, in both modes. A conversational action (asking about allergies, the consent talk, raising a concern with the anaesthetist) opens it: bars slide in, the
    /// character turns to the trainee and reacts, and a dialogue card stands beside them with what was said on both sides. In menu mode the card offers the next things to say to this character as choices (the
    /// catalogue's conversational entries the engine allows now); choosing one says it (<see cref="Phrasebook"/>, varied wording) and the character answers (written fresh by the dialogue service when signed in,
    /// grounded by the engine; the authored line otherwise). In voice mode the card lists what can be said and the trainee speaks; the same card can switch to choices at any time. Leaving, walking away or a long
    /// silence closes it. Presentation only: every choice goes through the action gateway as a menu action, the engine decides.
    /// </summary>
    public sealed class ConversationScene : MonoBehaviour
    {
        public static ConversationScene Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._canvas != null;
        public const float IdleSeconds = 40f, WalkAway = 4f;
        public const int MaxChoices = 6, MaxLines = 6;

        public string Role { get; private set; } = "";
        public Interactable Character { get; private set; }
        public readonly List<(string who, string text)> Lines = new List<(string, string)>();
        public readonly List<CatalogueEntry> Choices = new List<CatalogueEntry>();
        /// <summary>Voice mode, but the trainee asked for the choices in this conversation.</summary>
        public bool ChoicesInVoiceMode;

        /// <summary>The dialogue card (tests check a new line does not rebuild it).</summary>
        public Canvas Card => _canvas;
        public string Transcript => _transcript != null ? _transcript.text : "";

        private Canvas _canvas;
        private TMP_Text _transcript;
        private float _lastActivity;
        private object _session;
        private ProcSense.VR.Audio.VoicePlayer _voice;
        private ProcSense.VR.Views.TeamVoicesView _team;

        private void Awake() { if (Instance != null && Instance != this) { Destroy(this); return; } Instance = this; }
        private void OnDestroy() { Unhook(); if (Instance == this) Instance = null; }

        /// <summary>A conversational action was accepted: open (or continue) the scene with that character and show what the trainee said.</summary>
        public void OnVerbal(SimAction action, PerformanceSpec spec)
        {
            if (!ActionPerformer.Enabled) return;
            bool reopened = !IsOpen || Role != spec.Role;
            if (reopened) Open(spec.Role, FindCharacter(spec.Role));
            string said = Phrasebook.SayOnce(action, LabelOf(action));
            if (_heard != null && _heardFrame == Time.frameCount) said = reopened ? _heard : null;   // spoken: OnSpoken already showed the words the trainee said (again only if the scene changed character)
            _heard = null;
            if (said != null) Add("You", said);
            if (IsOpen && !reopened) Redraw();                                                     // what may be said next has changed: the choices are built again once per action
            if (Character != null) ProcSense.VR.Views.CharacterReactions.For(Character)?.Trigger(ProcSense.VR.Views.CharacterReactions.State.Acknowledge, 1.2f);
        }

        private string _heard;
        private string _linesAsked;
        private int _added;
        private int _heardFrame = -1;

        /// <summary>Voice mode (DT-328): the trainee spoke. The scene opens with the person spoken to (the addressee, else the one already in the scene, else the patient), even without a menu, and the
        /// transcript shows the words as said. An action the sentence starts in the same frame does not add them twice.</summary>
        public void OnSpoken(string text, string addressee)
        {
            if (!ActionPerformer.Enabled || !InteractionMode.Voice || string.IsNullOrWhiteSpace(text)) return;
            string role = addressee == "anaesthesia" ? "anaesthetist" : !string.IsNullOrEmpty(addressee) ? addressee : IsOpen ? Role : "patient";
            if (!IsOpen || Role != role) Open(role, FindCharacter(role));
            Add("You", text);
            _heard = text.Trim();
            _heardFrame = Time.frameCount;
        }

        public void Open(string role, Interactable character)
        {
            Role = role; Character = character; Lines.Clear(); ChoicesInVoiceMode = false;
            _session = SimulationHost.Instance != null ? SimulationHost.Instance.Session : null;
            var head = ActionPerformer.HeadSource();
            if (head != null) StartCoroutine(Cinematic.Bars(head, true));
            if (ContextPanel.Open != null) ContextPanel.Open.Close();                       // the dialogue card replaces the action card for now
            if (character != null)
            {
                character.GetComponentInParent<ProcSense.VR.Views.PatientReactions>()?.Address();
                character.GetComponentInParent<ProcSense.VR.Views.CharacterPresenter>()?.Address();
                if (character.EntityType != "patient" && head != null) StaffApproach.Begin(character, head);      // staff turn to the trainee and come over to talk
            }
            Hook();
            _lastActivity = Time.unscaledTime;
            Redraw();
        }

        public void Close()
        {
            Unhook();
            if (Character != null) StaffApproach.End(Character);
            if (_canvas != null) Destroy(_canvas.gameObject);
            _canvas = null; _transcript = null;
            Character = null; Role = "";
            var head = ActionPerformer.HeadSource();
            if (head != null && isActiveAndEnabled) StartCoroutine(Cinematic.Bars(head, false));
        }

        private void Update()
        {
            if (!IsOpen) return;
            var host = SimulationHost.Instance;
            var head = ActionPerformer.HeadSource();
            bool gone = host == null || !ReferenceEquals(host.Session, _session);
            bool away = head != null && Character != null && Vector3.Distance(Flat(head.position), Flat(Character.transform.position)) > WalkAway;
            bool options = ContextPanel.Open != null;          // the trainee clicked a character: its own window lists its options, so the dialogue card steps aside
            if (gone || away || options || Time.unscaledTime - _lastActivity > IdleSeconds) Close();
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        /// <summary>The trainee's words for the options on the card, written for this moment (once per change of card or conversation).</summary>
        private void RequestLines()
        {
            if (!isActiveAndEnabled || Choices.Count == 0) return;
            string asked = Role + "|" + _added + "|" + string.Join(",", Choices.Select(c => c.Id));
            if (asked == _linesAsked) return;
            _linesAsked = asked;
            StartCoroutine(TraineeLines.Fetch(Role, Lines.ToList(), Choices.ToList()));
        }

        public void Add(string who, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Lines.Add((who, text.Trim())); _added++;
            if (who != "You" && IsOpen) RequestLines();                             // someone answered: the trainee's next words are written again to follow on from it
            while (Lines.Count > MaxLines) Lines.RemoveAt(0);
            _lastActivity = Time.unscaledTime;
            if (_transcript != null) _transcript.text = TranscriptText();          // a new line changes only the transcript: no rebuilt card on the Quest each time someone speaks
            else if (IsOpen) Redraw();
        }

        private string TranscriptText() =>
            Lines.Count == 0 ? "..." : string.Join("\n", Lines.Select(l => (l.who == "You" ? "<color=#8FC7FF>You:</color> " : l.who.Length == 0 ? "<i>" : "<b>" + l.who + ":</b> ") + l.text + (l.who.Length == 0 ? "</i>" : "")));

        // ------------------------------------------------------------------ what the characters say

        private void Hook()
        {
            Unhook();
            _voice = FindAnyObjectByType<ProcSense.VR.Audio.VoicePlayer>();
            _team = FindAnyObjectByType<ProcSense.VR.Views.TeamVoicesView>();
            if (_voice != null) _voice.Started += OnLine;
            if (_team != null) _team.Spoke += OnSpoke;
        }

        private void Unhook()
        {
            if (_voice != null) _voice.Started -= OnLine;
            if (_team != null) _team.Spoke -= OnSpoke;
            _voice = null; _team = null;
        }

        private void OnLine(ProcSense.VR.Audio.VoiceLine line) { if (line != null) Add(Speaker(line.Speaker), line.Text); }
        private void OnSpoke(string role, string text, string voice) => Add(Speaker(role), text);

        private string Speaker(string role)
        {
            switch (role)
            {
                case "patient": return Character != null && Role == "patient" ? NameOf(Character) : "Patient";
                case "nurse": return "Nurse";
                case "anaesthesia": case "anaesthetist": return "Anaesthetist";
                case "doctor": return "Doctor";
                default: return string.IsNullOrEmpty(role) ? "" : char.ToUpperInvariant(role[0]) + role.Substring(1);
            }
        }

        private static string NameOf(Interactable who)
        {
            var host = SimulationHost.Instance;
            if (who != null && who.EntityType == "patient" && host != null && host.Session != null)
            {
                string name = host.Session.Case.Identity?.FullName ?? "";
                if (!string.IsNullOrEmpty(name)) return name.Split(' ')[0];
            }
            return "Patient";
        }

        // ------------------------------------------------------------------ the card

        public static Interactable FindCharacter(string role)
        {
            Interactable best = null;
            var head = ActionPerformer.HeadSource();
            foreach (var i in Interactable.All)
            {
                if (i == null || !i.isActiveAndEnabled || i.EntityType != role) continue;
                bool shown = ActionPerformer.IsShown(i), bestShown = best != null && ActionPerformer.IsShown(best);
                if (best == null || shown && !bestShown || shown == bestShown && head != null && Vector3.Distance(i.transform.position, head.position) < Vector3.Distance(best.transform.position, head.position)) best = i;   // the body the trainee sees first, then the nearest
            }
            return best;
        }

        private static string LabelOf(SimAction action)
        {
            var cat = InteractionCatalogue.Current;
            var e = cat.Entries.Values.FirstOrDefault(x => x.Verb == action.Verb && x.Params.All(p => action.Params.TryGetValue(p.Key, out var v) && v == p.Value));
            return e != null ? e.Label : action.Verb.Replace('_', ' ');
        }

        /// <summary>The conversational entries of this character the trainee may choose now (all of them in the examination, where nothing is greyed).</summary>
        public static List<CatalogueEntry> ChoicesFor(string role)
        {
            var list = new List<CatalogueEntry>();
            var cat = InteractionCatalogue.Current;
            if (!cat.Entities.TryGetValue(role, out var entity)) return list;
            var host = SimulationHost.Instance;
            foreach (var group in entity.Groups)
                foreach (var id in group.Entries)
                {
                    if (!cat.Entries.TryGetValue(id, out var entry) || entry.HasForm || entry.Confirm || list.Contains(entry)) continue;
                    var probe = new SimAction(entry.Verb, "patient", Channel.Vr, new Dictionary<string, string>(entry.Params));
                    var spec = PerformanceTable.For(probe);
                    if (spec == null || spec.Kind != PerformanceKind.Converse) continue;
                    if (ModeGate.PracticeAids && host != null && host.Session != null)
                    {
                        try { if (!CheckCache.Check(host.Session, probe).Accepted) continue; }
                        catch (System.InvalidOperationException) { }
                    }
                    list.Add(entry);
                    if (list.Count >= MaxChoices) return list;
                }
            return list;
        }

        public void Redraw()
        {
            var head = ActionPerformer.HeadSource();
            if (head == null) return;
            if (_canvas != null) Destroy(_canvas.gameObject);
            const float W = 760, H = 940;
            _canvas = Kit.Canvas("Conversation", transform, new Vector2(W, H), 1f);
            Vector3 anchor = Character != null ? Character.transform.position + Vector3.up * 1.35f : head.position + new Vector3(head.forward.x, 0, head.forward.z).normalized * 1.1f;
            var (pos, rot) = PanelPlacement.PlaceClear(anchor, head.position, PanelPlacement.PhysicsBlocked(head.position));
            _canvas.transform.SetPositionAndRotation(pos, rot);
            var t = _canvas.transform;
            Kit.Panel(t, "Background", Vector2.zero, new Vector2(W, H));
            bool voice = InteractionMode.Voice && !ChoicesInVoiceMode;
            string title = Role == "patient" ? NameOf(Character) : Speaker(Role);
            Kit.Header(t, title, voice ? "Talk to them: hold the trigger and speak" : "Choose what to say", new Vector2(24, 20), W - 48 - 80, null);
            Kit.Button(t, null, new Vector2(W - 24 - 64, 20), new Vector2(64, 64), ButtonKind.Icon, UiIcons.Cancel, Close).name = "Button Leave";
            // the exchange so far
            float y = 110;
            _transcript = Kit.Text(t, "Transcript", TranscriptText(), new Vector2(28, y), new Vector2(W - 56, 330), TextStyle.Body, null, TextAlignmentOptions.BottomLeft);
            _transcript.overflowMode = TextOverflowModes.Truncate;
            y += 350;
            Choices.Clear();
            Choices.AddRange(ChoicesFor(Role));
            RequestLines();
            if (voice)
            {
                Kit.Text(t, "Say", "You can say:", new Vector2(28, y), new Vector2(W - 56, 40), TextStyle.Caption, UiTheme.Current.HintText);
                y += 44;
                var examples = Choices.Select(c => c.VoiceExamples.FirstOrDefault() ?? c.Label).Take(5).ToList();
                Kit.Text(t, "Examples", examples.Count == 0 ? "Ask them anything about their care." : string.Join("\n", examples.Select(e => "• \"" + e + "\"")), new Vector2(28, y), new Vector2(W - 56, 250), TextStyle.Body);
                Kit.Button(t, "Show choices instead", new Vector2(28, H - 24 - Kit.ButtonHeight), new Vector2(W - 56, Kit.ButtonHeight), ButtonKind.Secondary, UiIcons.MenuMode, () => { ChoicesInVoiceMode = true; Redraw(); });
                return;
            }
            if (Choices.Count == 0) Kit.Text(t, "None", "Nothing more to say to them right now.", new Vector2(28, y), new Vector2(W - 56, 60), TextStyle.Body, UiTheme.Current.HintText);
            foreach (var entry in Choices)
            {
                var e = entry;
                var b = Kit.Button(t, e.Label, new Vector2(28, y), new Vector2(W - 56, 62), ButtonKind.Secondary, null, null);
                var emitter = b.gameObject.AddComponent<ContextButtonEmitter>();
                emitter.ConfigureParams(e.Verb, e.Params);
                b.onClick.AddListener(() =>
                {
                    var o = emitter.Fire();                                                    // the same emitter and gateway as the character's own window (ContextPanel.Send)
                    if (o == null || o.Accepted) return;                                       // accepted: OnVerbal adds the line and rebuilds the choices
                    if (Character != null) ProcSense.VR.Views.CharacterReactions.For(Character)?.Trigger(ProcSense.VR.Views.CharacterReactions.State.Refuse, 2f);
                    Add("", ModeGate.PracticeAids ? HintTexts.Readable(o.RejectReason) : "Not now.");   // the examination names no reason
                });
                y += 70;
            }
        }
    }
}
