using ProcSense.VR.Flow;
using ProcSense.VR.Login;
using UnityEditor;
using UnityEngine;

namespace ProcSense.EditorTools.QA
{
    /// <summary>Scenario QA helper: once Play mode shows the sign-in screen, signs in with the instant demo sign-in (as a tester taps it) and reports when the game menu is up.</summary>
    public static class QaPlay
    {
        /// <summary>One step of getting into the game; call it until it returns "menu".</summary>
        public static string Advance()
        {
            if (!EditorApplication.isPlaying) return "not playing";
            if (Object.FindAnyObjectByType<MenuFlowInstaller>() != null && MenuFlow.Current != null) return "menu";
            var login = Object.FindAnyObjectByType<DemoLoginView>();
            if (login == null) return "loading";
            if (!login.IsReady) return "login not ready";
            if (!login.Completed) login.InstantSignIn();
            return "signing in";
        }
    }
}
