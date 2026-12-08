using System;
using System.Collections;
using System.Security.Cryptography;
using System.Text;
using ProcSense.VR.Auth;
using UnityEngine;

namespace ProcSense.VR.Sync
{
    [Serializable] internal class PackageOfferDto { public string package_hash, scenario, level, case_id, spine; public string[] focus; }

    /// <summary>What fetching a generated scenario package gave: the package text ready for <see cref="ProcSense.VR.Bridge.SimulationHost.StartFromPackage"/>, or a plain sentence saying why not and whether an authored case should be played instead.</summary>
    public sealed class FetchedPackage
    {
        public bool Ok;
        public string Text = "";
        public string Hash = "";
        public string CaseId = "";
        public string Error = "";
        /// <summary>True when the trainee can simply play an authored case: no network, no pool, nothing left in the pool. False for an answer that is a fault (a package that does not match its hash).</summary>
        public bool PlayAuthoredInstead;
        /// <summary>True when the package came from the device's cache (P3-NET-14); <see cref="Error"/> then holds the message to show.</summary>
        public bool Cached;
        /// <summary>The weak areas a generated case was chosen to practise (empty for a pooled one).</summary>
        public string[] Focus = new string[0];
    }

    /// <summary>
    /// Fetches the next pre-generated scenario package from the service (plan p1-live-scenario-generation-s10, DT-199): `POST /scenario-packages/next` names a package from the pool, `GET /scenario-packages/{hash}` returns its bytes, and the client refuses
    /// anything whose SHA-256 is not the address it asked for. It never decides what may be played: the engine's mode gate does, and every failure leaves the authored cases exactly as they were.
    /// </summary>
    public static class PackageClient
    {
        public static string Sha256Hex(string text)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")));
                var sb = new StringBuilder(64);
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>P3-NET-14: asks the laptop for the next package and caches a good one; when the laptop cannot supply one (offline, no pool, none left) the cached last good package for this family and level is used, else the caller plays an authored case (PlayAuthoredInstead). A fault (hash mismatch) is never papered over with the cache.</summary>
        public static IEnumerator FetchNextCached(AuthService auth, PackageCache cache, string scenario, string level, Action<FetchedPackage> done)
        {
            FetchedPackage fetched = null;
            yield return FetchNext(auth, scenario, level, r => fetched = r);
            if (cache != null)
            {
                if (fetched.Ok) cache.Save(scenario, level, fetched.Hash, fetched.Text);
                else if (fetched.PlayAuthoredInstead) { var old = cache.Load(scenario, level); if (old != null) fetched = old; }
            }
            done(fetched);
        }

        /// <summary>A case built now for this person from their history (ADR-0033). <paramref name="mode"/> "assessment" gets no step guidance with it.</summary>
        public static IEnumerator FetchGenerated(AuthService auth, string scenario, string level, string mode, Action<FetchedPackage> done) =>
            Fetch(auth, "/scenario-packages/generate", "{\"scenario\":\"" + scenario + "\",\"level\":\"" + level + "\",\"mode\":\"" + mode + "\"}", done);

        /// <summary>Asks the service to build this person's next case in the background (DT-327); nothing comes back but whether it started. Never fails loudly: a warm-up is only an optimisation.</summary>
        public static IEnumerator Prepare(AuthService auth, string scenario, string level, string mode)
        {
            if (auth == null || !auth.IsSignedIn) yield break;
            yield return auth.Authorized("POST", "/scenario-packages/prepare", "{\"scenario\":\"" + scenario + "\",\"level\":\"" + level + "\",\"mode\":\"" + mode + "\"}", r => { });
        }

        public static IEnumerator FetchNext(AuthService auth, string scenario, string level, Action<FetchedPackage> done) =>
            Fetch(auth, "/scenario-packages/next", "{\"scenario\":\"" + scenario + "\",\"level\":\"" + level + "\"}", done);

        private static IEnumerator Fetch(AuthService auth, string path, string body, Action<FetchedPackage> done)
        {
            if (auth == null || !auth.IsSignedIn) { done(new FetchedPackage { Error = "Sign in to fetch a new scenario.", PlayAuthoredInstead = true }); yield break; }
            HttpResult offer = default;
            yield return auth.Authorized("POST", path, body, r => offer = r);
            if (offer.NetworkError) { done(new FetchedPackage { Error = "Cannot reach the service right now.", PlayAuthoredInstead = true }); yield break; }
            if (offer.Status == 503 || offer.Status == 404) { done(new FetchedPackage { Error = "The service has no new scenario ready.", PlayAuthoredInstead = true }); yield break; }
            if (!offer.Ok) { done(new FetchedPackage { Error = "The service could not offer a scenario (" + offer.Status + ").", PlayAuthoredInstead = true }); yield break; }
            PackageOfferDto dto = null;
            try { dto = JsonUtility.FromJson<PackageOfferDto>(offer.Body); } catch (ArgumentException) { }
            if (dto == null || string.IsNullOrEmpty(dto.package_hash) || dto.package_hash.Length != 64) { done(new FetchedPackage { Error = "The service's answer was not understood." }); yield break; }
            HttpResult bytes = default;
            yield return auth.Authorized("GET", "/scenario-packages/" + dto.package_hash, null, r => bytes = r);
            if (bytes.NetworkError) { done(new FetchedPackage { Error = "Cannot reach the service right now.", PlayAuthoredInstead = true }); yield break; }
            if (!bytes.Ok) { done(new FetchedPackage { Error = "The service could not send the scenario (" + bytes.Status + ").", PlayAuthoredInstead = true }); yield break; }
            if (Sha256Hex(bytes.Body) != dto.package_hash) { done(new FetchedPackage { Error = "The scenario that arrived does not match its hash and was not used." }); yield break; }
            done(new FetchedPackage { Ok = true, Text = bytes.Body, Hash = dto.package_hash, CaseId = dto.case_id, Focus = dto.focus ?? new string[0] });
        }
    }
}
