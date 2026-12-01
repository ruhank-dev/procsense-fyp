using System.Collections.Generic;
using UnityEngine;

namespace ProcSense.VR.Interaction
{
    /// <summary>
    /// P3-CTX-02: marks something in a room the player can point at to get its contextual actions: the entity type of content/ui/interactions.json (patient, nurse, doctor, anaesthetist,
    /// porter, monitor, records, theatre_team), an id, the anchor the panel sits beside, the renderers the highlight tints, and the name voice uses for it. Presentation only: it sends no
    /// actions and holds no clinical state. Every live one is in <see cref="All"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Interactable : MonoBehaviour
    {
        /// <summary>The entity types of the catalogue (content/ui/interactions.json "entities").</summary>
        public static readonly string[] Types = { "patient", "nurse", "doctor", "anaesthetist", "porter", "monitor", "records", "theatre_team" };

        [SerializeField] private string entityId = "";
        [SerializeField] private string entityType = "";
        [SerializeField] private Transform panelAnchor;
        [SerializeField] private string voiceName = "";
        [SerializeField] private List<Renderer> highlight = new List<Renderer>();

        public string EntityId { get => string.IsNullOrEmpty(entityId) ? name : entityId; set => entityId = value; }
        public string EntityType { get => entityType; set => entityType = value; }
        public Transform PanelAnchor { get => panelAnchor != null ? panelAnchor : transform; set => panelAnchor = value; }
        public string VoiceName { get => string.IsNullOrEmpty(voiceName) ? DefaultVoiceName(entityType) : voiceName; set => voiceName = value; }
        public List<Renderer> Highlight => highlight;

        private static readonly List<Interactable> Live = new List<Interactable>();
        public static IReadOnlyList<Interactable> All => Live;

        private void OnEnable() { if (!Live.Contains(this)) Live.Add(this); }
        private void OnDisable() => Live.Remove(this);

        /// <summary>The words a trainee would use for it ("the nurse", "the monitor").</summary>
        public static string DefaultVoiceName(string type)
        {
            switch (type)
            {
                case "theatre_team": return "theatre team";
                case "porter": return "porter";
                case "records": return "notes";
                default: return type ?? "";
            }
        }

        /// <summary>Sets it up: type, id, anchor (a "head" bone when there is one, else the top of its bounds), and the renderers under it.</summary>
        public static Interactable Mark(GameObject go, string type, string id = null)
        {
            var i = go.GetComponent<Interactable>() ?? go.AddComponent<Interactable>();
            i.entityType = type;
            if (!string.IsNullOrEmpty(id)) i.entityId = id;
            i.highlight.Clear();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer) && !(r is LineRenderer) && r.GetComponentInParent<Canvas>() == null) i.highlight.Add(r);
            if (i.panelAnchor == null) i.panelAnchor = FindHead(go.transform) ?? TopAnchor(i);
            i.RefreshHitboxes();
            return i;
        }

        // ------------------------------------------------------------- hitboxes (Quest test 1 Dec 2026)

        private readonly List<Bounds> _boxes = new List<Bounds>();
        private int _boxesFrom = -1;
        private float _nextRefresh;

        /// <summary>
        /// Quest test 1 Dec 2026: "I have to manoeuvre around to find the perfect angle" and "I click the doctor and the receptionist opens". One world box round everything an entity is
        /// made of was far bigger than the person, so the trigger hit empty space. Each part now has its own box, in the entity's own space (it turns with the person); a ray must touch one.
        /// </summary>
        public IReadOnlyList<Bounds> Hitboxes
        {
            get
            {
                if (_boxesFrom != highlight.Count || Time.unscaledTime >= _nextRefresh) RefreshHitboxes();   // people move and change pose
                return _boxes;
            }
        }

        /// <summary>How far a hitbox reaches past a person's bones (the flesh round the skeleton).</summary>
        public const float BonePadding = .11f;
        /// <summary>A part longer than this is the room or a fixture, not the thing to point at (the charting counter came with a 5 x 3 x 4 m part).</summary>
        public const float MaxPart = 2.5f;

        public void RefreshHitboxes()
        {
            _boxes.Clear();
            _boxesFrom = highlight.Count;
            _nextRefresh = Time.unscaledTime + .5f;
            var toLocal = transform.worldToLocalMatrix;
            var big = new List<Bounds>();
            foreach (var r in highlight)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is SkinnedMeshRenderer skin && skin.bones != null && skin.bones.Length > 0)
                {
                    // a person: the box round the skeleton as posed now (the mesh's own bounds were twice the body), padded for the flesh
                    Bounds body = default; bool any = false;
                    foreach (var bone in skin.bones)
                    {
                        if (bone == null) continue;
                        var p = toLocal.MultiplyPoint3x4(bone.position);
                        if (!any) { body = new Bounds(p, Vector3.zero); any = true; } else body.Encapsulate(p);
                    }
                    if (!any) continue;
                    body.Expand(BonePadding * 2f / Mathf.Max(.01f, transform.lossyScale.x));
                    _boxes.Add(body);
                    continue;
                }
                Bounds local; Matrix4x4 toWorld;
                if (r is SkinnedMeshRenderer) { local = r.bounds; toWorld = Matrix4x4.identity; }
                else { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; local = mf.sharedMesh.bounds; toWorld = r.transform.localToWorldMatrix; }
                var box = new Bounds(toLocal.MultiplyPoint3x4(toWorld.MultiplyPoint3x4(local.center)), Vector3.zero);
                for (int c = 0; c < 8; c++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    box.Encapsulate(toLocal.MultiplyPoint3x4(toWorld.MultiplyPoint3x4(corner)));
                }
                if (box.size.sqrMagnitude <= 1e-6f) continue;
                var worldSize = Vector3.Scale(box.size, transform.lossyScale);
                if (Mathf.Max(worldSize.x, worldSize.y, worldSize.z) > MaxPart) big.Add(box);
                else _boxes.Add(box);
            }
            if (_boxes.Count == 0) _boxes.AddRange(big);   // only room-sized parts: better than nothing
        }
        /// <summary>The distance along the ray to the nearest of this entity's hitboxes, or false when the ray touches none (only its enabled parts count).</summary>
        public bool RayHits(Ray worldRay, out float distance)
        {
            distance = float.MaxValue;
            var boxes = Hitboxes;
            if (boxes.Count == 0) return false;
            var local = new Ray(transform.InverseTransformPoint(worldRay.origin), transform.InverseTransformVector(worldRay.direction));   // a vector: a scaled entity scales the direction too
            foreach (var b in boxes)
            {
                if (b.Contains(local.origin)) continue;   // the hand is inside this part (standing next to the doctor): it is not what is pointed at (QA run 1 Dec 2026)
                if (!b.IntersectRay(local, out float d)) continue;
                float world = Vector3.Distance(worldRay.origin, transform.TransformPoint(local.GetPoint(d)));
                if (world < distance) distance = world;
            }
            return distance < float.MaxValue;
        }

        private static Transform FindHead(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "head" || t.name == "Bip01 Head" || t.name.EndsWith(" head") || t.name == "Head") return t;
            return null;
        }

        private static Transform TopAnchor(Interactable i)
        {
            if (i.highlight.Count == 0) return i.transform;
            var b = i.highlight[0].bounds;
            foreach (var r in i.highlight) b.Encapsulate(r.bounds);
            var a = new GameObject("Panel anchor").transform;
            a.SetParent(i.transform, false);
            a.position = new Vector3(b.center.x, b.max.y, b.center.z);
            return a;
        }
    }
}
