using System;
using System.Collections;
using System.Linq;
using ProcSense.VR.Auth;
using ProcSense.VR.Views;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProcSense.VR.Voice
{
    /// <summary>The microphone behind a seam, so push-to-talk is tested without hardware.</summary>
    public interface IMicrophone
    {
        bool Begin(out int sampleRate);
        float[] End();
    }

    public sealed class UnityMicrophone : IMicrophone
    {
        private AudioClip _clip;
        private string _device;

        /// <summary>True when the app may record. On the Quest the microphone is a runtime permission: without it Unity records silence.</summary>
        public static bool Allowed
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#else
                return true;
#endif
            }
        }

        /// <summary>Shows the system microphone prompt if the permission is missing (Android only; nothing elsewhere).</summary>
        public static void AskPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Allowed) UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
#endif
        }

        /// <summary>The recording rate: 16 kHz when the device takes it (0/0 caps mean any rate), else the nearest rate it supports; the encoder resamples to 16 kHz.</summary>
        public static int PickRate(int min, int max) => min == 0 && max == 0 ? WavEncoder.SampleRate : Math.Max(min, Math.Min(max, WavEncoder.SampleRate));

        public bool Begin(out int sampleRate)
        {
            sampleRate = WavEncoder.SampleRate;
            if (!Allowed) { AskPermission(); return false; }
            if (Microphone.devices.Length == 0) return false;
            _device = Microphone.devices[0];
            Microphone.GetDeviceCaps(_device, out int min, out int max);
            sampleRate = PickRate(min, max);
            _clip = Microphone.Start(_device, false, WavEncoder.MaxSeconds, sampleRate);
            return _clip != null;
        }

        public float[] End()
        {
            if (_clip == null) return new float[0];
            int position = Microphone.GetPosition(_device);
            int heard = Math.Min(position, _clip.samples);
            Microphone.End(_device);
            var samples = new float[Math.Max(0, heard) * _clip.channels];
            if (samples.Length > 0) _clip.GetData(samples, 0);
            float peak = 0f;
            foreach (var s in samples) peak = Math.Max(peak, Math.Abs(s));
            Debug.Log($"[Voice] mic '{_device}' rate {_clip.frequency} channels {_clip.channels} position {position} samples {samples.Length} peak {peak:0.0000} allowed {Allowed}");
            _clip = null;
            return samples;
        }
    }

    /// <summary>
    /// Push to talk (plan p1-voice-input-s01, hook 6): <see cref="Press"/> starts recording, <see cref="Release"/> ends it, cuts the clip at 15 s, sends it to the recogniser and raises <see cref="Transcribed"/> with the words.
    /// Silence and a recogniser that is not sure give a plain message (and nothing is asked or credited); an unreachable service gives "use the tablet". The clip is sent to the service's own recogniser (faster-whisper), never
    /// to a cloud model, and it is not stored. Binding the button of the controller to <see cref="Press"/> and <see cref="Release"/> is the headset layer's job; <see cref="PushToTalkView"/> offers a world-space button.
    /// </summary>
    public sealed class PushToTalk : MonoBehaviour
    {
        public IMicrophone Mic = new UnityMicrophone();
        public Func<AuthService> Auth = () => AuthService.Current;
        public event Action<string> Transcribed;
        public event Action<string> StatusChanged;
        /// <summary>Raised when recording starts and stops, so the speaker can be muted while the trainee talks (no echo into the microphone).</summary>
        public event Action<bool> RecordingChanged;
        /// <summary>Set by the headset layer to <see cref="VoiceHealthState.Offline"/>: voice never blocks play, so offline means the tablet menu at once.</summary>
        public Func<bool> Offline = () => false;
        /// <summary>True while a character is speaking: a clip recorded meanwhile waits until the character has finished (T-VC4).</summary>
        public Func<bool> CharacterSpeaking = () => false;
        public bool Recording { get; private set; }
        public string Status { get; private set; } = "";
        /// <summary>The voice feedback table (P3-VOX-07); null uses <see cref="VoiceFeedback.Loaded"/>.</summary>
        public VoiceFeedback FeedbackTable;
        /// <summary>The feedback phrase of the last recognition failure (ASR_FAILED, SERVICE_OFFLINE), or null after a usable recognition.</summary>
        public VoiceFeedbackLine LastFeedback { get; private set; }
        /// <summary>Raised with the feedback phrase of a recognition failure, so the voice path can speak it.</summary>
        public event Action<VoiceFeedbackLine> FeedbackGiven;
        /// <summary>The last status invites the trainee to say it again (shows the say-again button).</summary>
        public bool CanRetry { get; private set; }
        public float RecordedSeconds { get; private set; }
        private int _rate;
        private float _startedAt;

        public const string MicPermissionMessage = "Allow the microphone (or Quest Settings > Apps > ProcSense > Permissions), then press Talk again.";

        private void Set(string status, bool retry = false) { Status = status; CanRetry = retry; StatusChanged?.Invoke(status); }

        /// <summary>Asks for the microphone as soon as voice is available, so the prompt does not interrupt the first spoken request.</summary>
        private void Start() { if (Mic is UnityMicrophone) UnityMicrophone.AskPermission(); }

        private void Feedback(string code)
        {
            var host = ProcSense.VR.Bridge.SimulationHost.Instance;
            bool practice = host == null || host.Session == null || host.Session.PracticeAids;
            LastFeedback = (FeedbackTable ?? VoiceFeedback.Loaded).Resolve(code, practice);
            Set(LastFeedback.Subtitle, LastFeedback.Retry);
            FeedbackGiven?.Invoke(LastFeedback);
        }

        public bool Press()
        {
            if (Recording) return false;
            if (Offline()) { Set(VoiceHealthState.OfflineBanner); return false; }
            if (!Mic.Begin(out _rate)) { Set(UnityMicrophone.Allowed ? "No microphone found: use the tablet." : MicPermissionMessage); return false; }
            Recording = true;
            _startedAt = Time.realtimeSinceStartup;
            Set("Listening...");
            RecordingChanged?.Invoke(true);
            return true;
        }

        /// <summary>After "Say that again, please": clears the message and listens again, so the trainee does not have to find the button first.</summary>
        public bool SayAgain()
        {
            if (Recording) return false;
            Set("");
            return Press();
        }

        /// <summary>Ends the recording; the answer is raised through <see cref="Transcribed"/> when it arrives.</summary>
        public void Release()
        {
            if (!Recording) return;
            Recording = false;
            RecordingChanged?.Invoke(false);
            var samples = Mic.End();
            RecordedSeconds = _rate > 0 ? samples.Length / (float)_rate : 0f;
            if (!WavEncoder.HasSpeech(samples, _rate)) { Set("I did not hear anything. Hold the button and speak.", true); return; }
            StartCoroutine(Send(WavEncoder.Encode(samples, _rate)));
        }

        public IEnumerator Send(byte[] wav)
        {
            if (CharacterSpeaking()) { Set("Waiting for them to finish..."); while (CharacterSpeaking()) yield return null; }
            if (Offline()) { Set(VoiceHealthState.OfflineBanner); yield break; }
            Set("Recognising...");
            AsrResult result = null;
            yield return AsrClient.Transcribe(Auth(), wav, r => result = r);
            if (result.Error == HttpResult.SupersededReason) yield break;                // a newer clip is being recognised: this late answer is dropped (P3-API-04)
            if (result.Unavailable) { Feedback(VoiceFeedback.ServiceOffline); yield break; }
            if (!result.Usable) { Feedback(VoiceFeedback.AsrFailed); yield break; }
            LastFeedback = null;
            Set("Heard: " + result.Text);
            Transcribed?.Invoke(result.Text);
        }
    }

    /// <summary>A world-space button that starts and stops <see cref="PushToTalk"/> (press once to talk, press again to send), with the status line under it.</summary>
    public sealed class PushToTalkView : MonoBehaviour
    {
        public PushToTalk Talk;
        public SpokenActionRouter Router;
        public VoiceHealth Health;
        public UnityClipPlayer Speaker;
        public Button SayAgainButton { get; private set; }
        public Canvas Canvas { get; private set; }
        public Button[] SuggestionButtons { get; private set; }
        public Button TalkButton { get; private set; }
        private TMP_Text _status, _caption;

        public void Build()
        {
            if (Canvas != null) return;
            Canvas = UiKit.WorldCanvas("Push to talk", transform, new Vector2(420, 280), 0.001f);   // 0.0006 until the Quest test of 8 Dec 2026: the reply was too small to read
            TalkButton = UiKit.MakeButton(Canvas.transform, "Talk", new Vector2(20, 14), new Vector2(380, 70), 28f);
            _caption = TalkButton.GetComponentInChildren<TMP_Text>();
            _status = UiKit.Label(Canvas.transform, "Status", "", new Vector2(20, 90), new Vector2(380, 60), 20, TextAlignmentOptions.TopLeft, UiKit.TextColor);
            TalkButton.onClick.AddListener(Toggle);
            SayAgainButton = UiKit.MakeButton(Canvas.transform, "Say again", new Vector2(20, 280), new Vector2(380, 50), 20f);
            SayAgainButton.onClick.AddListener(() => { if (Talk != null) Talk.SayAgain(); });
            SayAgainButton.gameObject.SetActive(false);
            SuggestionButtons = new[] { UiKit.MakeButton(Canvas.transform, "Suggestion 1", new Vector2(20, 160), new Vector2(380, 50), 20f), UiKit.MakeButton(Canvas.transform, "Suggestion 2", new Vector2(20, 220), new Vector2(380, 50), 20f) };
            for (int i = 0; i < SuggestionButtons.Length; i++)
            {
                int index = i;
                SuggestionButtons[i].onClick.AddListener(() => { if (Router != null && index < Router.Suggestions.Count) Router.Confirm(Router.Suggestions[index]); });
                SuggestionButtons[i].gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (SuggestionButtons == null) return;
            if (SayAgainButton != null && Talk != null)
            {
                bool again = !Talk.Recording && Talk.CanRetry;
                if (SayAgainButton.gameObject.activeSelf != again) SayAgainButton.gameObject.SetActive(again);
            }
            if (_status != null && Talk != null)                                               // what the trainee needs to read: the recogniser, then what was understood, then which model answered
            {
                string text = string.Join("\n", new[] { Talk.Status, Router != null ? Router.Status : "", Router != null && Router.Talk != null ? Router.Talk.Status : "" }.Where(x => !string.IsNullOrEmpty(x)).Distinct());
                if (_status.text != text) _status.text = text;
            }
            int n = Router != null ? Router.Suggestions.Count : 0;
            var tablet = Router != null ? Router.Tablet : null;
            for (int i = 0; i < SuggestionButtons.Length; i++)
            {
                bool on = i < n;
                if (SuggestionButtons[i].gameObject.activeSelf != on) SuggestionButtons[i].gameObject.SetActive(on);
                if (on) { var label = SuggestionButtons[i].GetComponentInChildren<TMP_Text>(); string want = "Yes: " + (tablet != null ? tablet.LabelOf(Router.Suggestions[i]) : Router.Suggestions[i]); if (label != null && label.text != want) label.text = want; }
            }
        }

        private void OnEnable()
        {
            Build();
            if (Talk == null) return;
            Talk.StatusChanged += OnStatus;
            Talk.RecordingChanged += OnRecording;
            Talk.FeedbackGiven += OnFeedback;
            if (Health != null) Talk.Offline = () => Health.State.Offline;
            if (Speaker != null) Talk.CharacterSpeaking = () => Speaker.IsPlaying;
            if (Indicator == null) { Indicator = gameObject.AddComponent<VoiceIndicator>(); Indicator.Init(Talk, Controller); }   // P3-VOX-09
        }

        /// <summary>The listening and processing indicator (P3-VOX-09), made the first time the view is enabled.</summary>
        public VoiceIndicator Indicator { get; private set; }
        /// <summary>The controller that carries the small listening ring (set by the headset layer before the view is enabled; none on the desktop).</summary>
        public Transform Controller;

        private void OnDisable()
        {
            if (Talk == null) return;
            Talk.StatusChanged -= OnStatus;
            Talk.RecordingChanged -= OnRecording;
            Talk.FeedbackGiven -= OnFeedback;
        }

        private void OnFeedback(VoiceFeedbackLine line) { if (Router != null && Router.Talk != null) Router.Talk.SayFeedback(line); }
        /// <summary>The cue just played for a recording change (P3-SND-08), for tests.</summary>
        public AudioClip LastCue { get; private set; }
        private AudioSource _cues;

        private void OnRecording(bool on)
        {
            if (Speaker != null) Speaker.SetMuted(on);
            if (ProcSense.VR.Audio.AudioDirector.Instance != null) ProcSense.VR.Audio.AudioDirector.Instance.Listen(on);   // the room ducks while the trainee talks (P3-SND-10)
            if (on)                                                                              // the person being looked at, or whose panel is open, listens (P3-ANI-04)
            {
                var head = Camera.main != null ? Camera.main.transform : null;
                var who = ProcSense.VR.Interaction.ContextPanel.Open != null ? ProcSense.VR.Interaction.ContextPanel.Open.Entity : ProcSense.VR.Interaction.AddresseeTarget.Gazed(head, ProcSense.VR.Interaction.Interactable.All);
                if (who != null) ProcSense.VR.Views.CharacterReactions.For(who)?.Trigger(ProcSense.VR.Views.CharacterReactions.State.Listening, 6f);
            }
            if (_cues == null) _cues = VoiceCues.MakeSource(gameObject);   // its own source: the speaker is muted while recording
            LastCue = VoiceCues.Play(_cues, on);
        }
        private void OnStatus(string s) { if (_status != null) _status.text = s; if (_caption != null) _caption.text = Talk != null && Talk.Recording ? "Send" : "Talk"; }

        public void Toggle()
        {
            if (Talk == null) return;
            if (Talk.Recording) Talk.Release(); else Talk.Press();
            OnStatus(Talk.Status);
        }
    }
}
