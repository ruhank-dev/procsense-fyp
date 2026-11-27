using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcSense.VR.Flow
{
    /// <summary>
    /// Scenario play test of 27 November 2026: at the main menu 20+ panels were on view (the tablet, the training board, the EMR, the ward checklist, the phone, the results, the WHO board,
    /// notices) before any case had started, so a trainee could not tell where to look. Outside a case (sign-in, consent, menu, surgery, briefing, results) only the game-flow menu and
    /// its chips show: every clinical panel's canvas is switched off, and back on the moment the case starts. Panels are recognised by the view that owns them (not by name). Room props
    /// with a screen (the monitor, the thermometer, the wristband label, the folder cover) stay as they are. It re-enables only canvases it switched off itself, and runs after FrontOnly
    /// so a panel seen from behind is not shown by mistake.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class PhasePanels : MonoBehaviour
    {
        /// <summary>The views whose panels belong to a running case.</summary>
        public static readonly string[] CaseViews =
        {
            "TabletView", "TrainingBoardView", "BoardSummon", "WardChecklistPanel", "ChecklistBoard", "EmrShell", "EmrPanelView", "ResultsView", "PhoneView",
            "DiagnosticsSceneView", "NoticeChipView", "PushToTalkView", "EventCardsView", "OrderPanelView",
        };

        public Func<MenuFlow> Flow = () => MenuFlow.Current;
        public bool CaseRunning { get; private set; } = true;
        public int Hidden => _hidden.Count;

        private readonly HashSet<Canvas> _hidden = new HashSet<Canvas>();
        private float _nextScan;
        private readonly List<Canvas> _targets = new List<Canvas>();

        /// <summary>True when a canvas belongs to a case panel: its own object or one of its parents carries one of <see cref="CaseViews"/>, or it is the debrief notice.</summary>
        public static bool IsCasePanel(Canvas c)
        {
            if (c == null || c.renderMode != RenderMode.WorldSpace) return false;
            if (c.name == "Debrief notice") return true;
            for (var t = c.transform; t != null; t = t.parent)
                foreach (var m in t.GetComponents<MonoBehaviour>())
                    if (m != null && Array.IndexOf(CaseViews, m.GetType().Name) >= 0) return true;
            return false;
        }

        private void LateUpdate() => Step(Time.unscaledTime);

        /// <summary>Hides or shows the case panels for the current phase (LateUpdate calls it; tests call it directly).</summary>
        public void Step(float time)
        {
            var flow = Flow?.Invoke();
            bool running = flow == null || flow.Phase == MenuPhase.Playing;   // without a game flow (tests, tools) nothing is hidden
            if (time >= _nextScan || running != CaseRunning)
            {
                _nextScan = time + .5f;
                _targets.Clear();
                foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.isRootCanvas && IsCasePanel(c)) _targets.Add(c);
            }
            CaseRunning = running;
            if (running)
            {
                foreach (var c in _hidden) if (c != null) c.enabled = true;
                _hidden.Clear();
                return;
            }
            foreach (var c in _targets)
                if (c != null && c.enabled) { c.enabled = false; _hidden.Add(c); }
        }

        private void OnDisable() { foreach (var c in _hidden) if (c != null) c.enabled = true; _hidden.Clear(); }
    }
}
