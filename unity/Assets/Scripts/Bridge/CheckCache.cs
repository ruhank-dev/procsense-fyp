using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.Core;
using ProcSense.Core.Actions;
using UnityEngine;

namespace ProcSense.VR.Bridge
{
    /// <summary>
    /// Session.Check rebuilds the whole session from its log on every call, so its cost grows with the time played. Quest test 28 Nov 2026: the guidance asked it every frame and the frame rate
    /// fell to about 27 by step 8 to 10. The answers are kept here until the log grows (an action or an event) or the session changes. A refusal is asked again after <see cref="RetryRefusedAfter"/>
    /// seconds of real time because it may only be waiting for the clock (a colleague's checklist item, a result coming back); an acceptance stays until the log changes.
    /// </summary>
    public static class CheckCache
    {
        public const float RetryRefusedAfter = 2f;

        private sealed class Answer { public Session.CheckResult Result; public float At; }

        private static Session _session;
        private static int _logCount = -1;
        private static readonly Dictionary<string, Answer> Answers = new Dictionary<string, Answer>();

        /// <summary>How many times the engine was really asked (tests).</summary>
        public static int EngineCalls { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear() { _session = null; _logCount = -1; Answers.Clear(); EngineCalls = 0; }

        public static Session.CheckResult Check(Session session, SimAction action) => Check(session, action, Time.unscaledTime);

        public static Session.CheckResult Check(Session session, SimAction action, float now)
        {
            int count = session.Log.Entries.Count;
            if (!ReferenceEquals(session, _session) || count != _logCount) { _session = session; _logCount = count; Answers.Clear(); }
            string key = Key(action);
            if (Answers.TryGetValue(key, out var a) && (a.Result.Accepted || (now >= a.At && now - a.At < RetryRefusedAfter))) return a.Result;
            EngineCalls++;
            var result = session.Check(action);
            Answers[key] = new Answer { Result = result, At = now };
            return result;
        }

        private static string Key(SimAction a) =>
            a.Verb + "|" + a.Target + "|" + string.Join(",", a.Params.Select(kv => kv.Key + "=" + kv.Value));   // Params is sorted
    }
}
