using System;
using ProcSense.Core;
using ProcSense.VR.Bridge;
using ProcSense.VR.Content;
using UnityEngine;

namespace ProcSense.VR.Flow
{
    /// <summary>
    /// Makes the game flow reachable in the shipped player (P3-02). Created by BootLoader once the real sign-in (DemoLoginView) has finished and Sys_Core has loaded. It waits for the SimulationHost, builds
    /// <see cref="MenuFlow"/> and the glass <see cref="FlowPanel"/> exactly as the PlayMode tests do, tells the flow that sign-in is done (the panel therefore opens at the consent step when a service identity is signed in,
    /// owner decision D2, then the Main Menu; never at the placeholder login screen), frees the mode lock taken by the host's fixed start-up case so Training or Test can be chosen, and keeps the panel in front of the player. Training or Test, the surgery, the drawn
    /// case and seed, Begin, Submit to OT, Results (with the Debrief) and Retry or New scenario then all go through MenuFlow. The panel is a world-space canvas, so the controller pointer works (UiKit adds the
    /// tracked-device raycaster). No scene is edited: the panel lives on this object, which lives on the Boot object.
    /// </summary>
    public sealed class MenuFlowInstaller : MonoBehaviour
    {
        public const float Distance = 1.5f, PlayingDistance = 1.45f, PlayingBelowEyes = .62f, LowerEdge = .4f;

        /// <summary>Test hook: a seed source (default is a random one per scenario).</summary>
        public static Func<ulong> SeedSource { get; set; }

        public MenuFlow Flow { get; private set; }
        public FlowPanel Panel { get; private set; }

        private GameObject _panelRoot;
        private MenuPhase _placedFor = (MenuPhase)(-1);
        private ProcSense.VR.Boot.RoomLoader _rooms;
        private bool _roomsLoading;
        private Vector3 _placedFromHead;
        public const float PlayingScale = .8f;
        private string _placedInRoom = "";
        /// <summary>The grip handle of the menu (Quest test 28 Nov: "let me move the menus myself").</summary>
        public ProcSense.VR.UI.Kit.PanelGrab Grab { get; private set; }
        private readonly System.Random _random = new System.Random();

        private void Update() => Install();

        /// <summary>Creates the flow and panel once the host exists; keeps the panel placed. Returns true when installed.</summary>
        public bool Install()
        {
            var host = SimulationHost.Instance;
            if (host == null) return false;
            if (Flow == null || Flow.Host != host)
            {
                if (_panelRoot != null) Destroy(_panelRoot);
                ModeChoice.Unlock();                                 // the host's start-up case locked the mode; nothing has been played, so the menu may choose
                Flow = new MenuFlow(host, UnityContentReader.ForThisPlatform(), SeedSource ?? NextSeed);
                _panelRoot = new GameObject("Game flow panel");
                _panelRoot.transform.SetParent(transform, false);
                Panel = _panelRoot.AddComponent<FlowPanel>();
                Panel.Build(Flow, _panelRoot.transform);
                var boot = GetComponent<ProcSense.VR.Boot.BootLoader>();
                if (boot != null && boot.LoginPrefab != null)
                {
                    Flow.OpenSignIn = closed => StartCoroutine(SignInOverlay.Run(boot.LoginPrefab, _panelRoot, () => { closed(); _placedFor = (MenuPhase)(-1); WarmUp(); }));
                    ProcSense.VR.Settings.InteractionMode.RequestSignIn = Flow.OpenSignIn;              // choosing voice in the settings asks for the same sign-in
                }
                // Quest test 28 Nov: "don't let the menus move with me". A change inside the same phase (a hint, the submit confirmation, a message) leaves the card where it is; a new phase places it.
                Flow.Changed += () => { if (Flow.Phase != _placedFor) _placedFor = (MenuPhase)(-1); };
                Grab = _panelRoot.AddComponent<ProcSense.VR.UI.Kit.PanelGrab>();
                var pause = _panelRoot.AddComponent<PauseMenu>();          // the pause menu on the controller's menu button (P3-MNU-08)
                pause.Flow = Flow;
                _panelRoot.AddComponent<FlowTransitions>().Attach(Flow, Panel);   // dip to dark on a new case, dim on the results (P3-ANI-10)
                var hint = new GameObject("Hint panel");                            // the lightbulb (P3-EXM-03), beside the menu while a case is played
                hint.transform.SetParent(_panelRoot.transform, false);
                hint.transform.localPosition = new Vector3(-.95f, 0f, .05f);
                hint.transform.localRotation = Quaternion.Euler(0f, -15f, 0f);
                hint.AddComponent<HintPanel>().Build(Flow, HintPanel.CostFrom(UnityContentReader.ForThisPlatform()));
                if (FindAnyObjectByType<ProcSense.VR.UI.Kit.WristMenu>() == null) new GameObject("Wrist menu host").AddComponent<ProcSense.VR.UI.Kit.WristMenu>();   // rides on the free hand once the rig exists (P3-CTX-07)
                if (FindAnyObjectByType<ProcSense.VR.Interaction.InteractableBinder>() == null) { var ib = new GameObject("Interactable binder"); ib.AddComponent<ProcSense.VR.Interaction.InteractableBinder>(); ib.AddComponent<ProcSense.VR.Interaction.InteractableSelector>(); ib.AddComponent<ProcSense.VR.Interaction.VoiceModeMenus>(); }   // the trigger on a person or thing opens their window (P3-CTX-03; back after the second Quest round of 29 Nov 2026: the work is done where it happens); voice mode hides the menus (P3-VOX-03)   // people, equipment and records can be pointed at (P3-CTX-02)
                if (FindAnyObjectByType<ProcSense.VR.UI.Training.GuidedPractice>() == null)   // training: steps in order, a wrong step goes back to the last correct one, and an arrow to the next (Quest test 23 Nov)
                { var guide = new GameObject("Guided practice"); guide.AddComponent<ProcSense.VR.UI.Training.GuidedPractice>(); guide.AddComponent<ProcSense.VR.UI.Training.GuidanceArrow>(); }
                if (FindAnyObjectByType<PhasePanels>() == null) new GameObject("Phase panels").AddComponent<PhasePanels>();   // outside a case only the menu shows (play test 27 Nov)
                ProcSense.VR.Views.RelaxedStanceScanner.Ensure();                                        // standing staff: arms at the sides, hands open (play test 27 Nov)
                ProcSense.VR.Audio.SoundPlayer.Ensure();                                                // music, stings, kit and feedback sounds (P3-SND-04/05, P3-MNU-10)
                if (FindAnyObjectByType<ProcSense.VR.UI.Training.CompletionFeedback>() == null) new GameObject("Completion feedback").AddComponent<ProcSense.VR.UI.Training.CompletionFeedback>();   // tick or toast per completed goal (P3-TRN-05)
                ProcSense.VR.Auth.ServiceStatus.Ensure();                                                 // polls the laptop (P3-NET-08)
                var chip = new GameObject("Connection chip");                                             // the status chip above the menu (P3-UIX-11)
                chip.transform.SetParent(_panelRoot.transform, false);
                chip.transform.localPosition = new Vector3(0f, .43f, 0f);
                chip.AddComponent<ProcSense.VR.UI.Kit.ConnectionChip>().Build();
                if (FindAnyObjectByType<ProcSense.VR.Voice.VoiceBanner>() == null) new GameObject("Voice banner host").AddComponent<ProcSense.VR.Voice.VoiceBanner>();   // voice lost: banner with "Use menus" (P3-VOX-10)
                Flow.SignedIn();                                     // sign-in finished before this object was made; the consent step (if any) comes next
                Place();
            }
            // While the rooms are still loading the trainee is moved to the bay when they finish, so the menu is placed again in front of them at that moment (Quest test 27 Nov: the menus stayed
            // behind in the hallway). The panel is never switched off for this: switching it off stopped the consent request it was running and left "Checking your privacy answers" for ever.
            var rooms = _rooms != null ? _rooms : (_rooms = FindAnyObjectByType<ProcSense.VR.Boot.RoomLoader>());
            bool loading = rooms != null && rooms.Busy;
            if (_roomsLoading && !loading) _placedFor = (MenuPhase)(-1);
            _roomsLoading = loading;
            // Quest test 28 Nov: the card stays where it was put (or where the trainee moved it with the grip) while they walk about the room, and comes along when they go into another room.
            if (rooms != null && !loading && _placedInRoom.Length > 0 && rooms.CurrentRoom != _placedInRoom && (Grab == null || !Grab.Held)) _placedFor = (MenuPhase)(-1);
            if (_placedFor != Flow.Phase) Place();
            return true;
        }

        private ulong NextSeed()
        {
            var b = new byte[8];
            _random.NextBytes(b);
            return BitConverter.ToUInt64(b, 0) & 0x7FFFFFFFFFFFFFFFUL;
        }

        /// <summary>
        /// How far in front of the eyes a panel can stand: the wanted distance, or just in front of the first wall, curtain or cupboard on the way (never nearer than 0.6 m), so world geometry never
        /// covers a menu (Quest test 23 Nov: the results panel behind the bay curtain). Triggers are ignored.
        /// </summary>
        /// <summary>The game-flow card's own canvas (not the hint panel's or the status chip's).</summary>
        private Canvas MainCanvas()
        {
            Canvas best = null; float area = 0f;
            foreach (var c in _panelRoot.GetComponentsInChildren<Canvas>())
            {
                if (!c.isRootCanvas || c.transform.parent == null || c.GetComponentInParent<HintPanel>() != null || c.GetComponentInParent<ProcSense.VR.UI.Kit.ConnectionChip>() != null) continue;
                var r = ((RectTransform)c.transform).rect; float a = r.width * r.height * c.transform.lossyScale.x * c.transform.lossyScale.y;
                if (a > area) { area = a; best = c; }
            }
            return best;
        }

        /// <summary>True when a panel of this half-size at this spot touches a collider, or a collider stands between the eyes and its centre or lower corners.</summary>
        public static bool Blocked(Vector3 head, Vector3 centre, Quaternion rot, Vector3 half)
        {
            if (Physics.CheckBox(centre, half, rot, ~0, QueryTriggerInteraction.Ignore)) return true;
            foreach (var k in new[] { Vector3.zero, new Vector3(-.9f, -.9f, 0f), new Vector3(.9f, -.9f, 0f), new Vector3(0f, -.9f, 0f), new Vector3(-.9f, .9f, 0f), new Vector3(.9f, .9f, 0f) })
            {
                var point = centre + rot * Vector3.Scale(k, half);
                var ray = point - head;
                if (Physics.Raycast(head, ray.normalized, ray.magnitude, ~0, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        /// <summary>After a sign-in, the service starts building this person's first generated cases in the background (DT-327), so "Sign In to Get Generated" does not wait for a build.</summary>
        private void WarmUp()
        {
            var auth = ProcSense.VR.Auth.AuthService.Current;
            if (auth == null || !auth.IsSignedIn) return;
            string mode = Flow.Mode == ProcSense.Core.SessionMode.Assessment ? "assessment" : "practice";
            foreach (var family in new[] { "S1", "S2" }) StartCoroutine(ProcSense.VR.Sync.PackageClient.Prepare(auth, family, "beginner", mode));
        }

        public static float ClearDistance(Vector3 eyes, Vector3 forward, float wanted, float nearest = .6f, float gap = .12f, System.Collections.Generic.IEnumerable<ProcSense.VR.Interaction.Interactable> entities = null)
        {
            float clear = wanted;
            if (Physics.Raycast(eyes, forward, out var hit, wanted + gap, ~0, QueryTriggerInteraction.Ignore)) clear = Mathf.Max(nearest, hit.distance - gap);
            // Quest test 8 Dec 2026: the consent card stood half inside the patient. People have no collider (they are picked by their hitboxes), so the ray above missed her.
            if (ProcSense.VR.Interaction.InteractableSelector.Pick(new Ray(eyes, forward), entities ?? ProcSense.VR.Interaction.Interactable.All, out float at) != null && at < clear + gap)
                clear = Mathf.Max(nearest, Mathf.Min(clear, at - gap));
            return clear;
        }

        private void Place()
        {
            _placedFor = Flow.Phase;
            if (_panelRoot == null) return;
            var cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (cam == null) return;
            var forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            _placedFromHead = cam.transform.position;
            _placedInRoom = _rooms != null ? _rooms.CurrentRoom : "";
            if (Grab != null) { Grab.Drop(); Grab.MovedByHand = false; }
            if (Flow.Phase == MenuPhase.Playing)
            {
                // During a case the panel is a low dashboard ahead, tilted to face the eyes. Quest test 27 Nov: it stood inside the bed and the over-bed table. A spot is used only when
                // the whole panel is clear of colliders and nothing stands between the eyes and it: from 1.1 m ahead towards the eyes, then higher, then to either side.
                _panelRoot.SetActive(true);
                _panelRoot.transform.localScale = Vector3.one * PlayingScale;   // smaller during a case: it has to fit beside a bed
                var head = cam.transform.position;
                var canvas = MainCanvas();
                Vector3 centreOffset = Vector3.zero, half = new Vector3(.55f, .38f, .03f);
                if (canvas != null)
                {
                    var c = new Vector3[4]; ((RectTransform)canvas.transform).GetWorldCorners(c);
                    var centre = (c[0] + c[2]) / 2f;
                    centreOffset = Quaternion.Inverse(_panelRoot.transform.rotation) * (centre - _panelRoot.transform.position);
                    half = new Vector3(Vector3.Distance(c[0], c[3]) / 2f, Vector3.Distance(c[0], c[1]) / 2f, .03f);
                }
                // ahead first; at a bedside where everything ahead is bed, turned a quarter to either side, then behind
                foreach (float turn in new[] { 0f, 50f, -50f, 100f, -100f, 180f })
                {
                    var dir = Quaternion.Euler(0f, turn, 0f) * forward;
                    var side = Vector3.Cross(Vector3.up, dir);
                    foreach (float below in new[] { .45f, .35f, .25f, .15f, .05f })
                        foreach (float d in new[] { 1.1f, .95f, .8f, .7f, .6f })
                            foreach (float s in new[] { 0f, .3f, -.3f, .55f, -.55f })
                            {
                                var spot = head + dir * d + side * s; spot.y = head.y - below;
                                var rot = Quaternion.LookRotation(spot - head, Vector3.up);
                                if (Blocked(head, spot, rot, half)) continue;
                                _panelRoot.transform.SetPositionAndRotation(spot - rot * centreOffset, rot);
                                return;
                            }
                }
                var low = head + forward * ClearDistance(head, forward, PlayingDistance);   // nothing clear (a cramped corner): the old dashboard spot
                low.y = head.y - PlayingBelowEyes;
                _panelRoot.transform.SetPositionAndRotation(low, Quaternion.LookRotation(low - head, Vector3.up));
                return;
            }
            // play test 27 Nov: the results panel stood in the bed and the patient's feet came through it. Its lower edge is checked too, not only the eye line.
            float clear = Mathf.Min(ClearDistance(cam.transform.position, forward, Distance), ClearDistance(cam.transform.position + Vector3.down * LowerEdge, forward, Distance, gap: .4f));   // a wider gap: the feet and the bedding stand out of the patient's collider
            _panelRoot.transform.localScale = Vector3.one;
            var pos = cam.transform.position + forward * clear;
            pos.y = cam.transform.position.y - 0.1f;
            _panelRoot.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(forward, Vector3.up));
            _panelRoot.SetActive(Flow.Phase != MenuPhase.Login);
        }
    }
}
