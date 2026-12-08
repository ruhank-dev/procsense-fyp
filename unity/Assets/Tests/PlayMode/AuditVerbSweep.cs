#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProcSense.Core;
using ProcSense.Core.Content;
using ProcSense.Core.Replay;
using ProcSense.Core.Workflow;
using ProcSense.VR.Bridge;
using UnityEngine;

namespace ProcSense.Tests.PlayMode
{
    /// <summary>
    /// Audit probe (30 Nov 2026), explicit, not a regression test: plays every golden script in tests/golden through the app's action gateway (menu source) in a live SimulationHost and
    /// counts, per verb, how often the engine accepted or refused it. Output: AUDIT_DIR/verb_sweep.json. It changes nothing in the project.
    /// </summary>
    public class AuditVerbSweep
    {
        private static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        [Test, Explicit("audit probe"), Timeout(3600000)]
        public void Sweep()
        {
            string outDir = Environment.GetEnvironmentVariable("AUDIT_DIR") ?? "D:/ProcSenseWork/audit"; Directory.CreateDirectory(outDir);
            var reader = new ProcSense.VR.Content.UnityContentReader(Path.Combine(Repo, "content"));
            foreach (var old in UnityEngine.Object.FindObjectsByType<SimulationHost>(FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            SimulationHost.SessionsDirectoryOverride = Path.Combine(Application.temporaryCachePath, "audit_sweep");
            var host = new GameObject("audit host").AddComponent<SimulationHost>(); host.AutoTick = false; host.SaveLogOnDestroy = false;
            var acc = new Dictionary<string, int>(); var rej = new Dictionary<string, int>(); var reasons = new Dictionary<string, Dictionary<string, int>>();
            int scripts = 0, failed = 0; var errors = new List<string>();
            try
            {
                foreach (var exp in Directory.GetFiles(Path.Combine(Repo, "tests", "golden"), "*.expected.json").OrderBy(x => x))
                {
                    string script = exp.Replace(".expected.json", ".actions.json");
                    if (!File.Exists(script)) continue;
                    try
                    {
                        string expected = File.ReadAllText(exp);
                        var header = MiniJson.Parse(expected) as Dictionary<string, object>;
                        string caseId = (string)header["case"]; ulong seed = ulong.Parse((string)header["seed"]);
                        var mode = (SessionMode)Enum.Parse(typeof(SessionMode), (string)header["mode"], true);
                        host.StartSession(caseId, seed, mode, reader, GoldenRun.Options(expected));
                        foreach (var a in ActionScript.Parse(File.ReadAllText(script)))
                        {
                            host.Tick(a.T - host.Session.Clock.SimSeconds);
                            var o = ActionGateway.Apply(host, a.Action, ActionSource.Menu);
                            string v = a.Action.Verb;
                            if (o == null || o.Accepted) acc[v] = (acc.TryGetValue(v, out var x) ? x : 0) + 1;
                            else
                            {
                                rej[v] = (rej.TryGetValue(v, out var y) ? y : 0) + 1;
                                if (!reasons.TryGetValue(v, out var d)) reasons[v] = d = new Dictionary<string, int>();
                                string r = o.RejectReason ?? ""; d[r] = (d.TryGetValue(r, out var z) ? z : 0) + 1;
                            }
                        }
                        scripts++;
                    }
                    catch (Exception e) { failed++; if (errors.Count < 10) errors.Add(Path.GetFileName(exp) + ": " + e.Message); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(host.gameObject); SimulationHost.SessionsDirectoryOverride = null; }
            var sb = new StringBuilder();
            sb.Append("{\n \"scripts\": ").Append(scripts).Append(", \"failed_scripts\": ").Append(failed).Append(",\n \"errors\": [").Append(string.Join(",", errors.Select(e => "\"" + e.Replace("\\", "/").Replace("\"", "'") + "\""))).Append("],\n \"verbs\": {\n");
            var all = acc.Keys.Union(rej.Keys).OrderBy(k => k).ToList();
            for (int i = 0; i < all.Count; i++)
            {
                string k = all[i]; acc.TryGetValue(k, out var a2); rej.TryGetValue(k, out var r2);
                string rs = reasons.TryGetValue(k, out var dd) ? string.Join(",", dd.OrderByDescending(p => p.Value).Take(3).Select(p => "\"" + p.Key.Replace("\"", "'") + "\":" + p.Value)) : "";
                sb.Append("  \"").Append(k).Append("\": {\"accepted\": ").Append(a2).Append(", \"refused\": ").Append(r2).Append(", \"top_refusals\": {").Append(rs).Append("}}").Append(i < all.Count - 1 ? "," : "").Append('\n');
            }
            sb.Append(" }\n}\n");
            File.WriteAllText(Path.Combine(outDir, "verb_sweep.json"), sb.ToString());
            Assert.Greater(scripts, 0, "no golden script played");
        }
    }
}
#endif
