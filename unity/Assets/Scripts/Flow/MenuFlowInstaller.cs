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
                Flow.Changed += () => _placedFor = (MenuPhase)(-1);
                var pause = _panelRoot.AddComponent<PauseMenu>();          // the pause menu on the controller's menu button (P3-MNU-08)
                pause.Flow = Flow;
                _panelRoot.AddComponent<FlowTransitions>().Attach(Flow, Panel);   // dip to dark on a new case, dim on the results (P3-ANI-10)
                var hint = new GameObject("Hint panel");                            // the lightbulb (P3-EXM-03), beside the menu while a case is played
                hint.transform.SetParent(_panelRoot.transform, false);
                hint.transform.localPosition = new Vector3(-.95f, 0f, .05f);
                hint.transform.localRotation = Quaternion.Euler(0f, -15f, 0f);
                hint.AddComponent<HintPanel>().Build(Flow, HintPanel.CostFrom(UnityContentReader.ForThisPlatform()));
                if (FindAnyObjectByType<ProcSense.VR.UI.Kit.WristMenu>() == null) new GameObject("Wrist menu host").AddComponent<ProcSense.VR.UI.Kit.WristMenu>();   // rides on the free hand once the rig exists (P3-CTX-07)
                if (FindAnyObjectByType<ProcSense.VR.Interaction.InteractableBinder>() == null) { var ib = new GameObject("Interactable binder"); ib.AddComponent<ProcSense.VR.Interaction.InteractableBinder>(); ib.AddComponent<ProcSense.VR.Interaction.InteractableSelector>(); ib.AddComponent<ProcSense.VR.Interaction.VoiceModeMenus>(); }   // selection (P3-CTX-03), voice mode hides the menus (P3-VOX-03)   // people, equipment and records can be pointed at (P3-CTX-02)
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
        public static float ClearDistance(Vector3 eyes, Vector3 forward, float wanted, float nearest = .6f, float gap = .12f)
        {
            if (Physics.Raycast(eyes, forward, out var hit, wanted + gap, ~0, QueryTriggerInteraction.Ignore)) return Mathf.Max(nearest, hit.distance - gap);
            return wanted;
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
            if (Flow.Phase == MenuPhase.Playing)
            {
                // During a case the panel is a low dashboard straight ahead, tilted to face the eyes: a glance down reads it and the bay stays in view. (It used to step 35° to the
                // left, which put it half off screen and over the hint panel: play test 27 Nov.)
                var low = cam.transform.position + forward * ClearDistance(cam.transform.position, forward, PlayingDistance);
                low.y = cam.transform.position.y - PlayingBelowEyes;
                _panelRoot.transform.SetPositionAndRotation(low, Quaternion.LookRotation(low - cam.transform.position, Vector3.up));
                _panelRoot.SetActive(true);
                return;
            }
            // play test 27 Nov: the results panel stood in the bed and the patient's feet came through it. Its lower edge is checked too, not only the eye line.
            float clear = Mathf.Min(ClearDistance(cam.transform.position, forward, Distance), ClearDistance(cam.transform.position + Vector3.down * LowerEdge, forward, Distance, gap: .4f));   // a wider gap: the feet and the bedding stand out of the patient's collider
            var pos = cam.transform.position + forward * clear;
            pos.y = cam.transform.position.y - 0.1f;
            _panelRoot.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(forward, Vector3.up));
            _panelRoot.SetActive(Flow.Phase != MenuPhase.Login);
        }
    }
}
