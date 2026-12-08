using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ProcSense.Core.Logging;
using ProcSense.VR.Auth;
using ProcSense.VR.Interaction;
using UnityEngine;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// The trainee's words for the options on the conversation card, written for this moment by the live model (the case, the person spoken to and the last turns), one request per card in the background.
    /// While it is on its way, or without a sign-in, the service or a usable line, the written wordings of <see cref="Phrasebook"/> are used. Words only: the option chosen is still the catalogue's action.
    /// </summary>
    public static class TraineeLines
    {
        public const string Route = "/dialogue/organisations/";

        /// <summary>The option id of a catalogue entry: its verb, with the topic for questions about a topic.</summary>
        public static string IdOf(string verb, IReadOnlyDictionary<string, string> ps) => ps != null && ps.TryGetValue("topic", out var t) && !string.IsNullOrEmpty(t) ? verb + ":" + t.ToLowerInvariant() : verb;

        public static string Body(string speakingTo, string patient, string caseSummary, IEnumerable<(string who, string text)> turns, IEnumerable<CatalogueEntry> options)
        {
            var sb = new StringBuilder("{\"speaking_to\":"); JsonText.Quote(sb, speakingTo ?? "patient");
            sb.Append(",\"patient\":"); JsonText.Quote(sb, Cut(patient, 80));
            sb.Append(",\"case\":"); JsonText.Quote(sb, Cut(caseSummary, 600));
            sb.Append(",\"turns\":[");
            sb.Append(string.Join(",", turns.Where(t => !string.IsNullOrWhiteSpace(t.text)).Reverse().Take(8).Reverse().Select(t => { var q = new StringBuilder("{\"who\":"); JsonText.Quote(q, Cut(t.who.Length == 0 ? "Narrator" : t.who, 40)); q.Append(",\"text\":"); JsonText.Quote(q, Cut(t.text, 400)); return q.Append('}').ToString(); })));
            sb.Append("],\"options\":[");
            sb.Append(string.Join(",", options.GroupBy(o => IdOf(o.Verb, o.Params)).Take(12).Select(g => { var q = new StringBuilder("{\"id\":"); JsonText.Quote(q, g.Key); q.Append(",\"meaning\":"); JsonText.Quote(q, Cut(g.First().Label, 120)); return q.Append('}').ToString(); })));
            return sb.Append("]}").ToString();
        }

        /// <summary>The lines in a reply (option id to words); empty when unreadable.</summary>
        public static Dictionary<string, string> Parse(string body)
        {
            var result = new Dictionary<string, string>();
            try
            {
                if (ProcSense.Core.Content.MiniJson.Parse(body) is Dictionary<string, object> root && root.TryGetValue("lines", out var l) && l is Dictionary<string, object> lines)
                    foreach (var kv in lines) if (kv.Value is string s && !string.IsNullOrWhiteSpace(s)) result[kv.Key] = s.Trim();
            }
            catch (System.Exception) { }
            return result;
        }

        /// <summary>Asks for the lines and puts them in <see cref="Phrasebook.Live"/> (replacing the earlier card's). Does nothing without a sign-in.</summary>
        public static IEnumerator Fetch(string speakingTo, IEnumerable<(string who, string text)> turns, List<CatalogueEntry> options)
        {
            var auth = AuthService.Current;
            var host = ProcSense.VR.Bridge.SimulationHost.Instance;
            if (auth == null || !auth.IsSignedIn || options == null || options.Count == 0 || host == null || host.Session == null) yield break;
            string summary = "";
            try { summary = ProcSense.Core.AIContext.ContextBuilder.Build(host.Session, host.Content, "patient", null, new List<ProcSense.Core.AIContext.ContextTurn>()).Dto.Case; }
            catch (System.Exception) { }
            HttpResult answer = default;
            float started = Time.realtimeSinceStartup;
            yield return auth.Authorized("POST", Route + auth.OrganisationId + "/trainee-lines", Body(speakingTo, Phrasebook.PatientName(), summary, turns.ToList(), options), r => answer = r);
            var lines = answer.Ok ? Parse(answer.Body) : new Dictionary<string, string>();
            Phrasebook.Live.Clear();
            foreach (var kv in lines) Phrasebook.Live[kv.Key] = kv.Value;
            Debug.Log($"[TraineeLines] {lines.Count}/{options.Count} lines for {speakingTo} in {Time.realtimeSinceStartup - started:0.0}s" + (answer.Ok ? "" : " (status " + answer.Status + ")"));
        }

        private static string Cut(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n);
    }
}
