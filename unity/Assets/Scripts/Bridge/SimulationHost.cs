using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProcSense.Core;
using ProcSense.Core.Actions;
using ProcSense.Core.Content;
using ProcSense.Core.Flow;
using ProcSense.Core.Observation;
using ProcSense.Core.Pipeline;
using ProcSense.Core.Replay;
using ProcSense.Core.Twin;
using ProcSense.Core.Workflow;
using ProcSense.VR.Content;
using ProcSense.VR.Sync;
using Unity.Profiling;
using UnityEngine;

namespace ProcSense.VR.Bridge
{
    /// <summary>
    /// Owns the one Core Session. Unity sends actions in (<see cref="Apply"/>) and reads the ObservableState out; it never changes
    /// simulation state itself. Any Core exception pauses the session instead of crashing, and the session log is saved so a
    /// headset session can be replayed headless.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class SimulationHost : MonoBehaviour
    {
        [SerializeField] private SessionConfig config;
        [SerializeField] private bool autoTick = true;
        [SerializeField] private float speed = 1f;

        public static SimulationHost Instance { get; private set; }

        public Session Session { get; private set; }
        /// <summary>The content the running session was built from (the speech interpretation reads the behaviour windows from it).</summary>
        public ContentPackage Content { get; private set; }
        public ObservableState Observable { get; private set; }
        // Public catalogue metadata only; patient results remain behind ObservableState disclosure.
        public IReadOnlyList<ProcSense.Core.Clinical.InvestigationDef> InvestigationCatalogue => Content?.Investigations.Tests ?? Array.Empty<ProcSense.Core.Clinical.InvestigationDef>();
        public IReadOnlyList<string> SampleTubes => Content?.Investigations.Tubes ?? Array.Empty<string>();
        public IReadOnlyList<string> SampleLabels => Content?.Investigations.Labels ?? Array.Empty<string>();
        public bool Paused { get; private set; }
        public string PauseReason { get; private set; } = "";

        /// <summary>Raised after an action or a time step changed what the trainee can perceive.</summary>
        public event Action<ObservableState> Changed;

        /// <summary>Raised when the session pauses because Core threw.</summary>
        public event Action<string> SessionPaused;

        public SessionConfig Config { get => config; set => config = value; }
        public bool AutoTick { get => autoTick; set => autoTick = value; }
        public bool SaveLogOnDestroy { get; set; } = true;

        /// <summary>The id the host gave this session when it started (written into the saved file's header, so the service stores it once however often it is sent).</summary>
        public string SessionId { get; private set; } = "";

        /// <summary>The version of the content this session was played with (written into the header; the service can only verify a version it holds).</summary>
        public string ContentVersion { get; private set; } = "unversioned";

        /// <summary>SHA-256 of the generated scenario package this session plays (line endings normalised), or empty for an authored case. Written to the session header so the server can replay the session against the same package.</summary>
        public string PackageHash { get; private set; } = "";

        /// <summary>Hash of the patient twin this session started from (a follow-up encounter), or empty. A session with a twin is saved beside its twin file and is not uploaded: the service cannot replay it without the twin.</summary>
        public string TwinHash { get; private set; } = "";
        private TwinSnapshot _twin;

        /// <summary>Test seam: where session files are saved (default: the application's data folder, `sessions`).</summary>
        public static string SessionsDirectoryOverride { get; set; }

        /// <summary>Raised once when the session has been saved and queued for upload.</summary>
        public event Action<string> SessionEnded;

        private bool _ended;

        /// <summary>True once the session has been ended (saved and queued).</summary>
        public bool Ended => _ended;

        /// <summary>Test seam: replaces the default subsystem chain (used to prove a Core exception pauses the session).</summary>
        public Func<ContentPackage, IEnumerable<ProcSense.Core.Pipeline.ISubsystem>> SubsystemFactory { get; set; }

        /// <summary>When true (the default, and always in the Editor and tests) a host with a SessionConfig starts that case at once. The shipped player turns it off (BootLoader) so the game flow's menu chooses and starts the session.</summary>
        public static bool AutoStartFromConfig = true;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // A duplicate service must never replace the running session or tick it twice.
                enabled = false;
                Destroy(this);
                return;
            }
            Instance = this;
            SimFeedback.Default.Attach(this);   // the feedback stream (P3-SES-10) reads every action and change of this host
            if (config != null && Session == null && AutoStartFromConfig) StartSession(config.caseId, (ulong)config.seed, ModeChoice.For(config.mode));
        }

        private void OnDestroy()
        {
            if (SaveLogOnDestroy) EndSession();
            if (Instance == this) Instance = null;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveSessionLog();
        }

        public void StartSession(string caseId, ulong seed, SessionMode mode, IContentReader reader = null, SessionOptions options = null)
        {
            PackageHash = "";
            TwinHash = "";
            _twin = null;
            reader = reader ?? UnityContentReader.ForThisPlatform();
            // the mode decides what may be loaded: assessment plays only a case approved for assessment (p0-evaluation-performance-s04); the service refuses the rest too
            var load = ContentMode.Load(reader, mode, false, caseId);
            if (!load.Package.Cases.ContainsKey(caseId))
                throw new ContentException("the case " + caseId + " cannot be played in " + mode.ToString().ToLowerInvariant() + " mode: " + string.Join("; ", load.Excluded.Select(e => e.Reason)));
            var content = load.Package;
            Content = content;
            Session = new Session(content.Cases[caseId], seed, mode, (SubsystemFactory ?? Subsystems.Default)(content), options);
            ModeChoice.Lock();                                            // from here to the end of the session the mode cannot be changed from a menu
            SessionId = Guid.NewGuid().ToString();
            ContentVersion = VersionOf(reader);
            _ended = false;
            Paused = false;
            PauseReason = "";
            Refresh();
        }

        /// <summary>
        /// Continues a session that was replayed from its saved log (SessionResume): it becomes the running session exactly as it stood when it was interrupted. The caller removes the old log file, because the
        /// next save writes the whole log again under a new session id.
        /// </summary>
        public void ResumeSession(Session session, ContentPackage content, IContentReader reader, string packageHash = "")
        {
            PackageHash = packageHash ?? "";
            TwinHash = "";
            _twin = null;
            Content = content;
            Session = session;
            ModeChoice.Lock();
            SessionId = Guid.NewGuid().ToString();
            ContentVersion = VersionOf(reader);
            _ended = false;
            Paused = false;
            PauseReason = "";
            Refresh();
        }

        /// <summary>
        /// Guided practice: goes back to before the last <paramref name="count"/> actions (Core's SessionRewind), keeping this session's id, content, package and pause state, so the upload, the
        /// results and every view simply carry on from the earlier state. Practice only; returns false (nothing changes) when the session may not go back.
        /// </summary>
        public bool Rewind(int count = 1)
        {
            if (Session == null || _ended) return false;
            Session back;
            try { back = SessionRewind.WithoutLast(Session, count); }
            catch (InvalidOperationException) { return false; }
            Session = back;
            SimFeedback.Default.Continue(back);   // the same session continued: nothing it already did is announced again
            Refresh();
            return true;
        }

        /// <summary>The patient as the session leaves them (plan p2-ai-advanced-simulation-s02): what a follow-up encounter starts from. Null without a session.</summary>
        public TwinSnapshot CaptureTwin() => Session == null ? null : PatientTwin.Capture(Session);

        /// <summary>
        /// Starts the follow-up encounter with the same patient (plan p2-ai-advanced-simulation-s02): the card of the case with the carried clock and vital signs, and the carried flags, behaviour and treatments put in before the first action.
        /// Practice only. The finished encounter is saved first, so nothing the trainee did is lost. Returns the twin hash.
        /// </summary>
        public string StartFollowUp(TwinSnapshot twin, ulong seed)
        {
            if (Session == null || Content == null) throw new InvalidOperationException("no encounter to follow up");
            if (Session.Mode == SessionMode.Assessment) throw new ContentException("A follow-up encounter is for practice only.");
            if (!Content.Cases.TryGetValue(twin.CaseId, out var card)) throw new ContentException("the case " + twin.CaseId + " is not in the content this session was built from");
            var next = new Session(PatientTwin.FollowUp(card, twin), seed, Session.Mode, (SubsystemFactory ?? Subsystems.Default)(Content));
            PatientTwin.Apply(next, twin);
            EndSession();                                                                // the encounter that ends is saved and queued as it was played
            Session = next;
            _twin = twin;
            TwinHash = twin.Hash();
            PackageHash = "";
            ModeChoice.Lock();
            SessionId = Guid.NewGuid().ToString();
            _ended = false;
            Paused = false;
            PauseReason = "";
            Refresh();
            return TwinHash;
        }

        private void Update()
        {
            if (autoTick) Tick(Time.deltaTime * speed);
        }

        /// <summary>Moves simulated time forward. Core runs whole 0.5 s steps and carries the remainder.</summary>
        /// <summary>
        /// Plays a generated scenario package (p1-live-scenario-generation-s10): the package is a content folder of one case file put in front of the real content, exactly as the command line does it. The case keeps the review status
        /// GENERATED_PRACTICE_ONLY and passes the same mode gate as every case (both modes, ADR-0033). In training its engine-proved step list guides the trainee; the examination never loads one. The events the package plans are given to the session, which restricts practice-mode events to them.
        /// Returns the package hash that SaveSessionLog writes into the header.
        /// </summary>
        public string StartFromPackage(string packageText, ulong seed, SessionMode mode, IContentReader real = null)
        {
            var package = new ScenarioPackageReader(packageText);
            var composite = new CompositeContentReader(package, real ?? UnityContentReader.ForThisPlatform());
            StartSession(package.CaseId, seed, mode, composite, new SessionOptions(PlannedEvents: package.PlannedEvents));
            PackageHash = package.PackageHash;
            KeepPackage(PackageHash, packageText);
            ProcSense.VR.UI.Training.TrainingPaths.Current.Register(package.CaseId, mode == SessionMode.Practice ? packageText : null);
            return PackageHash;
        }

        // profiler markers (p0-vr-platform-s07): Core's tick and actions show up by name in the Unity and OVR Metrics captures
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("ProcSense.Core.Tick");
        private static readonly ProfilerMarker ApplyMarker = new ProfilerMarker("ProcSense.Core.Apply");

        public void Tick(double dt)
        {
            if (Session == null || Paused) return;
            long before = Session.Clock.Steps;
            try { using (TickMarker.Auto()) Session.Tick(dt); }
            catch (Exception e) { Pause(e); return; }
            if (Session.Clock.Steps != before) Refresh();
        }

        /// <summary>Raised after every action the host applied, accepted or refused, so a view (the nurse's subtitles) can show what it caused. It must not change the session.</summary>
        public event Action<SimAction, ActionOutcome> Applied;

        /// <summary>The only way Unity changes the simulation. A Core exception pauses the session and returns a rejection.</summary>
        public ActionOutcome Apply(SimAction action)
        {
            if (Session == null || Paused) return Rejected(Paused ? "SESSION_PAUSED" : "NO_SESSION");
            try
            {
                ActionOutcome outcome;
                using (ApplyMarker.Auto()) outcome = Session.Apply(action);
                Refresh();
                Applied?.Invoke(action, outcome);
                return outcome;
            }
            catch (Exception e)
            {
                Pause(e);
                return Rejected("SESSION_PAUSED");
            }
        }

        private static string VersionOf(IContentReader reader)
        {
            try { return ContentManifestCheck.Version(reader); }
            catch (Exception e) when (e is IOException || e is ContentException || e is ArgumentException) { return "unversioned"; }
        }

        /// <summary>Where the sessions are saved.</summary>
        public static string SessionsDirectory => SessionsDirectoryOverride ?? Path.Combine(Application.persistentDataPath, "sessions");

        /// <summary>The copy of a generated scenario kept beside the sessions, so an interrupted session on it can be resumed.</summary>
        public static string PackageFile(string hash) => Path.Combine(SessionsDirectory, "packages", hash + ".json");

        /// <summary>The score baseline a kept generated scenario gives for this mode, or null (not a generated session, or the copy is gone).</summary>
        public static int? PackageBaseline(string hash, SessionMode mode)
        {
            if (string.IsNullOrEmpty(hash) || !File.Exists(PackageFile(hash))) return null;
            try { return new ScenarioPackageReader(File.ReadAllText(PackageFile(hash))).CreditBaseline(mode); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ContentException) { Debug.LogWarning("The scenario's score baseline could not be read: " + e.Message); return null; }
        }

        private static void KeepPackage(string hash, string text)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PackageFile(hash)));
                File.WriteAllText(PackageFile(hash), text);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("The scenario could not be kept for resuming: " + e.Message); }
        }

        /// <summary>Writes the session as JSONL (header + log) to the data folder; the CLI's replay and verify commands read it. The header carries the session id, the content version and the engine version.
        /// The file name holds the session id, so saving again (the app is paused, then closed) replaces the same file.</summary>
        public string SaveSessionLog()
        {
            if (Session == null || Session.Log.Count == 0) return null;
            string dir = SessionsDirectoryOverride ?? Path.Combine(Application.persistentDataPath, "sessions");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, Session.Case.Id + "_" + Session.Seed + "_" + SessionId + ".jsonl");
            if (_twin != null)
            {
                file = Path.Combine(dir, Session.Case.Id + "_" + Session.Seed + "_followup_" + TwinHash.Substring(0, 12) + "_" + SessionId + ".jsonl");
                File.WriteAllText(Path.ChangeExtension(file, ".twin.json"), _twin.ToJson());                       // the replay needs the twin the encounter started from
            }
            File.WriteAllText(file, SessionFile.Write(Session, new SessionMeta(SessionId, ContentVersion, PackageHash)));
            return file;
        }

        /// <summary>The session is over (the player finished or the app is closing): saves it and queues it for upload for the person who is signed in. Safe to call more than once; only the first call does anything.</summary>
        public string EndSession()
        {
            if (_ended) return null;
            string file = SaveSessionLog();
            if (file == null) return null;
            _ended = true;
            ModeChoice.Unlock();
            if (_twin == null) SessionUploader.Enqueue(SessionId, file);          // a follow-up encounter stays on the device with its twin file: the service cannot replay it without the twin
            SessionEnded?.Invoke(SessionId);
            return file;
        }

        private void Refresh()
        {
            Observable = Session.Observable;
            Changed?.Invoke(Observable);
        }

        private void Pause(Exception e)
        {
            Paused = true;
            PauseReason = e.GetType().Name + ": " + e.Message;
            Debug.LogError("[ProcSense] Core threw, session paused. " + e);
            SessionPaused?.Invoke(PauseReason);
        }

        private static ActionOutcome Rejected(string reason)
        {
            var o = new ActionOutcome();
            o.Reject(reason);
            return o;
        }
    }
}
