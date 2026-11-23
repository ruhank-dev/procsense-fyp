using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.Core;
using ProcSense.VR.Bridge;
using ProcSense.VR.Content;
using ProcSense.VR.Settings;
using ProcSense.VR.UI.Kit;
using ProcSense.VR.UI.Theme;
using UnityEngine;

namespace ProcSense.VR.UI.Training
{
    /// <summary>One correction of guided practice: the step the trainee was on, what they did, and why it was not right.</summary>
    public sealed class GuidedMistake
    {
        public string StepId = "", StepLabel = "", Verb = "", Reason = "";
        /// <summary>True when the action was accepted and had to be undone; false for a refusal, which changed nothing.</summary>
        public bool Undone;
    }

    /// <summary>
    /// Guided practice (owner's request after the Quest test of 23 November 2026): in training the steps are done in the board's order and done correctly. After every action the engine decides;
    /// this only reads what it decided. An action is a mistake when the engine refused it (the engine is what keeps the clinical order: a step done too early is refused), or when it raised a
    /// new penalty or critical score item. A mistake is shown ("Not quite: …, back to: …"), counted, and undone: the session goes back to before that action (SimulationHost.Rewind, Core's
    /// SessionRewind), so the trainee always continues from the last correct action. Hints, pause and submit are never mistakes; a refusal by the gateway that never reached the engine changes
    /// nothing to undo. Off in the examination, and when the setting is off.
    /// </summary>
    public sealed class GuidedPractice : MonoBehaviour
    {
        public const float ToastDistance = .85f, ToastBelowEyes = .32f;
        public static readonly string[] Neutral = { "request_hint", "pause", "resume", "submit_patient", "wait", "time_skip" };

        public static GuidedPractice Instance { get; private set; }

        public Func<SimulationHost> Host = () => SimulationHost.Instance;
        public Func<bool> Playing = () => ProcSense.VR.Flow.MenuFlow.Current != null && ProcSense.VR.Flow.MenuFlow.Current.Phase == ProcSense.VR.Flow.MenuPhase.Playing;
        public Func<Transform> Head = () => Camera.main != null ? Camera.main.transform : null;
        public TrainingGuide Guide;

        public readonly List<GuidedMistake> Mistakes = new List<GuidedMistake>();
        /// <summary>The step the trainee is on (the board's objective) and its words.</summary>
        public string Current { get; private set; } = "";
        public string CurrentLabel { get; private set; } = "";
        public string LastMessage { get; private set; } = "";
        public event Action<GuidedMistake> Corrected;

        public bool Active => GameSettings.Current.guidedPractice && ModeGate.PracticeAids && (Playing?.Invoke() ?? false) && Host?.Invoke()?.Session != null;

        private readonly List<SimFeedbackEvent> _events = new List<SimFeedbackEvent>();
        private Session _session;
        private int _settledLog;
        private HashSet<string> _settledPenalties = new HashSet<string>();
        private Canvas _toastCanvas;
        private KitToast _toast;

        private void OnEnable() { Instance = this; SimFeedback.Default.Raised += OnFeedback; }
        private void OnDisable() { SimFeedback.Default.Raised -= OnFeedback; if (Instance == this) Instance = null; }
        private void OnDestroy() { if (_toastCanvas != null) Destroy(_toastCanvas.gameObject); }

        public void OnFeedback(SimFeedbackEvent e)
        {
            if (e.Kind == FeedbackKind.ActionAccepted || e.Kind == FeedbackKind.ActionRejected || e.Kind == FeedbackKind.GoalCompleted || e.Kind == FeedbackKind.ScoreItem) _events.Add(e);
        }

        private void LateUpdate() => Settle();

        private TrainingGuide GuideNow()
        {
            if (Guide == null) { try { Guide = TrainingGuide.Load(UnityContentReader.ForThisPlatform()); } catch (Exception) { } }
            return Guide;
        }

        /// <summary>Judges what happened since the last settled state and undoes a mistake (LateUpdate calls it; tests call it directly).</summary>
        public void Settle()
        {
            var host = Host?.Invoke();
            var s = host != null ? host.Session : null;
            if (s == null) { _session = null; _events.Clear(); return; }
            if (!ReferenceEquals(s, _session)) { Remember(s, host); _events.Clear(); Mistakes.Clear(); return; }   // a new case: start fresh
            int added = s.Log.Count - _settledLog;
            if (added <= 0) { _events.Clear(); return; }
            var events = _events.ToList();
            _events.Clear();
            var last = s.Log.Entries[s.Log.Count - 1];
            string reason = Active && !Neutral.Contains(last.Verb) ? Judge(s, host, events, last) : null;
            if (reason == null) { Remember(s, host); return; }

            var mistake = new GuidedMistake { StepId = Current, StepLabel = CurrentLabel, Verb = last.Verb, Reason = reason, Undone = last.Accepted };
            // A refused action changed nothing in the patient, so there is nothing to undo: it is marked and stays in the record (the board explains the engine's reason from it). An accepted
            // action that counts against the trainee is undone, back to the state before it.
            if (last.Accepted && !host.Rewind(added)) { Remember(s, host); return; }
            Mistakes.Add(mistake);
            Remember(host.Session, host);
            LastMessage = "Not quite: " + reason + (CurrentLabel.Length > 0 ? "\nBack to: " + CurrentLabel : "");
            KitEvents.Raise(KitEvents.Error);
            ShowToast(LastMessage);
            Corrected?.Invoke(mistake);
        }

        /// <summary>Why this action is not the right next step, or null when it is.</summary>
        private string Judge(Session s, SimulationHost host, List<SimFeedbackEvent> events, ProcSense.Core.Logging.LogEntry last)
        {
            if (!last.Accepted)
            {
                var refused = events.LastOrDefault(e => e.Kind == FeedbackKind.ActionRejected);
                string why = HintTexts.Readable(refused != null && refused.Ids.Count > 2 ? refused.Ids[2] : last.Reject);
                return why.Length > 0 && why != HintTexts.NotNow ? why : "that cannot be done yet";
            }
            // The order that matters clinically is the engine's own: it refuses a step done too early (above). The guide's section order is a teaching order that a good trainee may
            // legitimately cross (asking about the last meal while taking the history completes the fasting goal early), so crossing it is not a mistake; the board and the arrow lead the way.
            var now = Penalties(s, host);
            var fresh = now.Where(p => !_settledPenalties.Contains(p.Key)).Select(p => p.Value).FirstOrDefault();
            if (fresh == null) return null;
            string words = ProcSense.VR.Flow.ResultsCardText.Clean(fresh).TrimEnd('.');
            return words.Length > 0 ? words : "that counts against you";
        }

        /// <summary>The penalty and critical lines of the debrief now, by item id, with their sentence.</summary>
        private static Dictionary<string, string> Penalties(Session s, SimulationHost host)
        {
            var map = new Dictionary<string, string>();
            if (host.Content == null) return map;
            try
            {
                foreach (var l in ProcSense.Core.Scoring.DebriefFacts.Build(s, host.Content).Lines)
                    if ((l.Status == "penalty" || l.Status == "critical") && !map.ContainsKey(l.Item)) map[l.Item] = l.Sentence;
            }
            catch (Exception) { }
            return map;
        }

        private void Remember(Session s, SimulationHost host)
        {
            _session = s;
            _settledLog = s.Log.Count;
            _settledPenalties = new HashSet<string>(Penalties(s, host).Keys);
            var guide = GuideNow();
            if (guide == null) return;
            var board = TrainingBoardText.Build(s, guide);
            Current = board.ObjectiveId ?? "";
            CurrentLabel = board.AllSteps.FirstOrDefault(x => x.Id == Current)?.Label ?? board.Objective ?? "";
        }

        private void ShowToast(string text)
        {
            var head = Head?.Invoke();
            if (_toastCanvas == null)
            {
                _toastCanvas = ProcSense.VR.UI.Kit.Kit.Canvas("Guided practice toast", null, new Vector2(640, 120), ToastDistance);
                _toast = ProcSense.VR.UI.Kit.Kit.Toast(_toastCanvas.transform, text, Vector2.zero, 640, UiIcons.Failed, UiTheme.Current.DangerText);
            }
            if (head != null)
            {
                var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                fwd.Normalize();
                _toastCanvas.transform.SetPositionAndRotation(head.position + fwd * ToastDistance + Vector3.down * ToastBelowEyes, Quaternion.LookRotation(fwd, Vector3.up));
            }
            _toast.Show(text, 4f);
        }
    }
}
