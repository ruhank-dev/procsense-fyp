using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.VR.Bridge;
using UnityEngine;

namespace ProcSense.VR.Views
{
    /// <summary>
    /// P3-AST-03: the patient in the bay looks like the case's patient. The scene holds one clothed Rocketbox patient per profile (female young, female adult, female older, male adult, male older), all lying on the bed, and only the one
    /// that fits the case's sex and age is active. The things that belong on the patient's body (the finger and arm sensor sockets, the wristband, the ear contact for the thermometer) are moved onto the same bones of the chosen body, so
    /// every binding the rest of the scene holds (the sensors' destinations, the nurse's wrist target) keeps working. Presentation only: it reads the case's sex and age and decides nothing clinical.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PatientProfiles : MonoBehaviour
    {
        [Serializable] public sealed class Profile { public string key = ""; public Transform root; }
        [Serializable] public sealed class Mount { public Transform item; [Tooltip("The bone it hangs on, by name (the Rocketbox skeleton names are the same on every avatar).")] public string bone = ""; }

        public const string Default = "male_adult";

        public List<Profile> profiles = new List<Profile>();
        public List<Mount> mounts = new List<Mount>();
        [Tooltip("The transport view hides the patient while they are away; it must follow the body that is shown.")] public PatientTransportView transport;
        public string Active { get; private set; } = "";
        private object session;

        /// <summary>The profile for a case: sex "F" or "M" and age in years. Women under 40 are young, under 65 adult, older after that; men from 65 are older, every other man is the adult.</summary>
        public static string KeyFor(string sex, long age)
        {
            bool woman = string.Equals(sex, "F", StringComparison.OrdinalIgnoreCase);
            if (woman) return age < 40 ? "female_young" : age < 65 ? "female_adult" : "female_older";
            return age >= 65 ? "male_older" : Default;
        }

        /// <summary>Shows the body for this profile (the default when it is not in the scene) and puts the mounted things on its bones. Returns the key now shown.</summary>
        public string Select(string key)
        {
            var next = profiles.FirstOrDefault(p => p.root != null && p.key == key) ?? profiles.FirstOrDefault(p => p.root != null && p.key == Default) ?? profiles.FirstOrDefault(p => p.root != null);
            if (next == null) return Active;
            if (Active == next.key && next.root.gameObject.activeSelf) return Active;
            foreach (var p in profiles) if (p.root != null) p.root.gameObject.SetActive(p == next);
            foreach (var m in mounts)
            {
                if (m.item == null) continue;
                var bone = next.root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == m.bone);
                if (bone != null && m.item.parent != bone) m.item.SetParent(bone, false);       // the local position and rotation are kept: the bone is the same one on every avatar
            }
            if (transport != null && transport.AdditionalBedsideVisuals != null)
                for (int i = 0; i < transport.AdditionalBedsideVisuals.Length; i++)
                    if (profiles.Any(p => p.root == transport.AdditionalBedsideVisuals[i])) transport.AdditionalBedsideVisuals[i] = next.root;
            GiveMouth(next.root);
            pendingSettle = next.root; settleFrame = Time.frameCount;
            Active = next.key;
            return Active;
        }

        /// <summary>Lip sync for the patient (P3-ANI-05): the jaw and visemes follow the audio while the patient's own line plays.</summary>
        private static void GiveMouth(Transform root)
        {
            if (root.GetComponent<PatientSpeechFace>() != null) return;
            var faces = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => PatientSpeechFace.HasMouth(r.sharedMesh)).ToArray();
            var reactions = root.GetComponent<PatientReactions>();
            if (faces.Length == 0 || reactions == null) return;
            var mouth = root.gameObject.AddComponent<PatientSpeechFace>(); mouth.Configure(faces); mouth.Gate = () => reactions.State.State == CharacterState.Speaking;
        }

        private Transform pendingSettle; private int settleFrame;
        private readonly HashSet<Transform> settled = new HashSet<Transform>();

        /// <summary>DT-331: the body rests on the mattress. Once posed, the smallest gap between the skin (baked) and the mattress surface right under it (the mattress mesh, in 4 cm cells, so a raised
        /// backrest counts where it is) is closed, sinking the body a centimetre and a half into the foam. At most 15 cm either way. Returns the distance moved down.</summary>
        public static float Settle(Transform root)
        {
            const float Cell = .04f;
            var top = new Dictionary<(int, int), float>();
            foreach (var mf in FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.name.StartsWith("Soft mattress") || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var r = mf.GetComponent<Renderer>(); if (r == null || !r.enabled || !mf.gameObject.activeInHierarchy) continue;
                var m = mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    var w = m.MultiplyPoint3x4(v); var key = (Mathf.FloorToInt(w.x / Cell), Mathf.FloorToInt(w.z / Cell));
                    if (!top.TryGetValue(key, out var y) || w.y > y) top[key] = w.y;
                }
            }
            if (top.Count == 0) return 0f;
            MattressTop = top;
            var gaps = new List<float>(); var hipGaps = new List<float>(); var headGaps = new List<float>();
            Transform pelvis = null, head = null;
            foreach (var t in root.GetComponentsInChildren<Transform>()) { if (t.name == "Bip01 Pelvis") pelvis = t; else if (t.name == "Bip01 Head") head = t; }
            var mesh = new Mesh();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!smr.enabled || !smr.gameObject.activeInHierarchy) continue;
                smr.BakeMesh(mesh);
                var tr = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                foreach (var v in mesh.vertices)
                {
                    var w = tr.MultiplyPoint3x4(v);
                    if (top.TryGetValue((Mathf.FloorToInt(w.x / Cell), Mathf.FloorToInt(w.z / Cell)), out var y))
                    {
                        gaps.Add(w.y - y);
                        if (pelvis != null && Flat(w - pelvis.position) < .3f) hipGaps.Add(w.y - y);         // the hips and back, which carry the weight
                        if (head != null && Flat(w - head.position) < .14f) headGaps.Add(w.y - y);
                    }
                }
            }
            Destroy(mesh);
            if (gaps.Count < 50) return 0f;
            float gap = Low(hipGaps.Count >= 50 ? hipGaps : gaps);                                // the hips rest on the mattress (a raised backrest does not hold the body up off it)
            float lift = gap + .015f;
            if (headGaps.Count >= 20) lift = Mathf.Min(lift, Low(headGaps) + .02f);              // but the head never sinks more than 2 cm into the pillow or backrest
            Debug.Log($"[PatientProfiles] skin-to-mattress gap: hips {(hipGaps.Count > 0 ? Low(hipGaps) : -1):0.000} m, head {(headGaps.Count > 0 ? Low(headGaps) : -1):0.000} m, whole body {Low(gaps):0.000} m");
            if (Mathf.Abs(lift) < .004f || Mathf.Abs(lift) > .15f) return 0f;
            root.position -= Vector3.up * lift;
            if (root.GetComponent<RestingArms>() == null) root.gameObject.AddComponent<RestingArms>();
            return lift;
        }

        /// <summary>The mattress surface height in 4 cm cells (world x, z), from the last settle; null before it.</summary>
        public static Dictionary<(int, int), float> MattressTop;
        public static float? TopAt(Vector3 p) => MattressTop != null && MattressTop.TryGetValue((Mathf.FloorToInt(p.x / .04f), Mathf.FloorToInt(p.z / .04f)), out var y) ? y : (float?)null;

        private static float Low(List<float> v) { v.Sort(); return v[v.Count / 100]; }      // the lowest one per cent: a stray vertex at the mattress's rounded edge does not decide it
        private static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

        private static Bounds Encapsulate(Bounds a, Bounds b) { a.Encapsulate(b); return a; }

        private void Update()
        {
            if (pendingSettle != null && Time.frameCount > settleFrame + 2)
            {
                if (settled.Add(pendingSettle)) Debug.Log($"[PatientProfiles] {pendingSettle.name} lowered onto the mattress by {Settle(pendingSettle):0.000} m");
                pendingSettle = null;
            }
            var host = SimulationHost.Instance; var now = host != null ? host.Session : null;
            if (ReferenceEquals(now, session)) return;
            session = now;
            // sex is in the case file (the running case card carries the age only)
            if (now != null && host.Content != null && host.Content.CaseFiles.TryGetValue(now.Case.Id, out var file)) Select(KeyFor(file.Identity.Sex, file.Identity.Age));
        }
    }
}
