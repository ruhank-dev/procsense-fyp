using System;

namespace ProcSense.VR.Settings
{
    /// <summary>
    /// Menu or voice (P3-VOX-02, ADR-0032 D3: voice in both Training and Examination). Kept in the settings record, so it survives a restart, and
    /// switchable at any time, also mid-session: switching is presentation only (which panels show, whether the talk button listens) and never
    /// reaches the engine, so the session state is the same before and after. Views subscribe to <see cref="Changed"/>. Recording the mode in the
    /// session log header comes with the session request (P3-SES-06), which reworks that header.
    /// </summary>
    public static class InteractionMode
    {
        /// <summary>Raised with the new mode after a real change (not when the same mode is chosen again).</summary>
        public static event Action<InteractionModeSetting> Changed;

        public static InteractionModeSetting Current => GameSettings.Current.interactionMode;
        /// <summary>Voice needs the person's own account (owner, 8 Dec 2026): the spoken conversation goes to the service under their sign-in. Playing locally without signing in keeps menus only.</summary>
        public static Func<bool> VoiceAllowed = () => ProcSense.VR.Auth.AuthService.Current != null && ProcSense.VR.Auth.AuthService.Current.IsSignedIn;
        /// <summary>Opens the sign-in screen and calls back when it closes (the menu installs it).</summary>
        public static Action<Action> RequestSignIn;
        /// <summary>Why voice was not switched on, for the settings card.</summary>
        public static string Notice { get; private set; } = "";

        /// <summary>Voice is in use: chosen AND signed in. A stored voice choice without a sign-in plays with menus.</summary>
        public static bool Voice => Current == InteractionModeSetting.Voice && VoiceAllowed();

        /// <summary>Chooses a mode. Voice without a sign-in opens the sign-in first and switches only if it succeeds; menus are always allowed. False when the mode did not change now.</summary>
        public static bool TrySet(InteractionModeSetting mode)
        {
            Notice = "";
            if (mode != InteractionModeSetting.Voice || VoiceAllowed()) { Set(mode); return true; }
            if (RequestSignIn == null) { Notice = "Sign in with your account to use voice. Menus stay available."; Changed?.Invoke(Current); return false; }
            RequestSignIn(() =>
            {
                if (VoiceAllowed()) Set(InteractionModeSetting.Voice);
                else { Notice = "Not signed in: voice stays off. You can keep playing with menus."; Changed?.Invoke(Current); }
            });
            return false;
        }

        /// <summary>The modes chosen during this run, in order, for the session record (P3-SES-06 writes them).</summary>
        public static System.Collections.Generic.IReadOnlyList<InteractionModeSetting> History => _history;
        private static readonly System.Collections.Generic.List<InteractionModeSetting> _history = new System.Collections.Generic.List<InteractionModeSetting>();

        public static void Set(InteractionModeSetting mode)
        {
            if (mode == Current) return;
            GameSettings.Update(s => s.interactionMode = mode);
            _history.Add(mode);
            Changed?.Invoke(mode);
        }

        public static void Toggle() => TrySet(Voice ? InteractionModeSetting.Menu : InteractionModeSetting.Voice);

        /// <summary>A new session starts its own history with the mode in use now.</summary>
        public static void BeginSession()
        {
            _history.Clear();
            _history.Add(Current);
        }
    }
}
