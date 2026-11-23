using System;
using System.Linq;
using ProcSense.Core.Replay;

namespace ProcSense.Core.Flow
{
    /// <summary>
    /// Guided practice (Quest test of 23 November 2026, owner's request): after a wrong action the trainee goes back to the last correct one. The session is rebuilt from its own log without its
    /// last <c>count</c> actions, by the same replay that verifies and resumes sessions, so the state is exactly what it was before the mistake and the log stays one the server can replay. Only
    /// a practice session may go back; the examination never does.
    /// </summary>
    public static class SessionRewind
    {
        public const string NotPractice = "REWIND_NOT_PRACTICE", NothingToUndo = "REWIND_NOTHING_TO_UNDO", NoChecker = "REWIND_NO_CHECKER";

        /// <summary>A new session equal to <paramref name="s"/> before its last <paramref name="count"/> logged actions, with the same checker; throws with a fixed code when it may not go back.</summary>
        public static Session WithoutLast(Session s, int count = 1)
        {
            if (s.Mode != SessionMode.Practice) throw new InvalidOperationException(NotPractice);
            if (s.Checker == null) throw new InvalidOperationException(NoChecker);
            if (count < 1 || s.Log.Count < count) throw new InvalidOperationException(NothingToUndo);
            var lines = SessionFile.Write(s).Split('\n').Where(l => l.Length > 0).ToList();
            var kept = string.Join("\n", lines.Take(lines.Count - count)) + "\n";
            var replay = SessionFile.Replay(kept, s.Checker.Content, s.Checker.Subsystems).Session;
            replay.Checker = s.Checker;
            return replay;
        }
    }
}
