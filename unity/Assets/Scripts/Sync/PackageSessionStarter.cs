using System;
using System.Collections;
using ProcSense.Core;
using ProcSense.Core.Content;
using ProcSense.VR.Auth;
using ProcSense.VR.Bridge;

namespace ProcSense.VR.Sync
{
    /// <summary>What <see cref="PackageSessionStarter"/> did: it started a generated scenario, or it did not and says why (the caller then starts an authored case, as it always could).</summary>
    public sealed class PackageStart
    {
        public bool Started;
        public string Hash = "";
        public string CaseId = "";
        public string Message = "";
        /// <summary>True when the authored cases are the right thing to play next (offline, nothing in the pool, assessment mode). False for a fault worth showing (a package that did not match its hash, or one the engine refused).</summary>
        public bool PlayAuthoredInstead;
        /// <summary>The weak areas the case was chosen to practise. Shown in training only.</summary>
        public string[] Focus = new string[0];
    }

    /// <summary>
    /// Fetch a generated scenario and start it (plan p1-live-scenario-generation-s10, ADR-0033): a case built for this person (<see cref="PackageClient.FetchGenerated"/>); in training only, else a pooled or cached one;
    /// then <see cref="SimulationHost.StartFromPackage"/>. The examination takes only a freshly built case. Every failure leaves the host as it was (no session is half-started) and the authored cases playable. Pass <see cref="PackageCache.Default"/> as cache to keep and reuse the last good package (P3-NET-14). A button or menu entry that calls this is scene work (Sannan, DC-02).
    /// </summary>
    public static class PackageSessionStarter
    {
        public static IEnumerator Run(AuthService auth, SimulationHost host, string scenario, string level, ulong seed, SessionMode mode, Action<PackageStart> done, IContentReader real = null, PackageCache cache = null)
        {
            bool exam = mode == SessionMode.Assessment;
            FetchedPackage fetched = null;
            yield return PackageClient.FetchGenerated(auth, scenario, level, exam ? "assessment" : "practice", r => fetched = r);
            if (fetched.Ok) { if (!exam) cache?.Save(scenario, level, fetched.Hash, fetched.Text); }
            else if (!exam && fetched.PlayAuthoredInstead) yield return PackageClient.FetchNextCached(auth, cache, scenario, level, r => fetched = r);
            if (!fetched.Ok) { done(new PackageStart { Message = fetched.Error, PlayAuthoredInstead = fetched.PlayAuthoredInstead }); yield break; }
            PackageStart result;
            try
            {
                string hash = host.StartFromPackage(fetched.Text, seed, mode, real);
                result = new PackageStart { Started = true, Hash = hash, CaseId = fetched.CaseId, Message = fetched.Cached ? fetched.Error : "", Focus = fetched.Focus };
            }
            catch (ContentException e)
            {
                result = new PackageStart { Message = "The scenario was refused: " + e.Message };
            }
            done(result);
        }
    }
}
