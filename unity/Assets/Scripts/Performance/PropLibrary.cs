using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// The project's equipment models the performances use (Assets/Prefabs/Equipment), by name. Loaded from Resources/Performance/PropLibrary. A copy is made visual-only before it is shown: no collider, no grab, no
    /// action emitter, so a performed prop can never send an action or block a ray. A name without a model gets a simple built shape.
    /// </summary>
    [CreateAssetMenu(menuName = "ProcSense/Prop library")]
    public sealed class PropLibrary : ScriptableObject
    {
        [Serializable] public struct Entry { public string Name; public GameObject Prefab; }
        public Entry[] Props = new Entry[0];

        private static PropLibrary _loaded;
        private static bool _tried;
        public static PropLibrary Loaded
        {
            get { if (!_tried) { _tried = true; _loaded = Resources.Load<PropLibrary>("Performance/PropLibrary"); } return _loaded; }
        }

        public GameObject Find(string name)
        {
            foreach (var e in Props) if (e.Name == name) return e.Prefab;
            return null;
        }

        /// <summary>A visual-only copy of the named prop scaled to about <paramref name="size"/> metres long, or a built shape when there is no model.</summary>
        public static GameObject Make(string name, float size, Color fallbackColor, PrimitiveType fallback = PrimitiveType.Cube, Vector3? fallbackScale = null)
        {
            var prefab = string.IsNullOrEmpty(name) || Loaded == null ? null : Loaded.Find(name);
            GameObject go;
            if (prefab != null)
            {
                var holder = new GameObject("prop holder");
                holder.SetActive(false);                                   // made under an inactive parent: none of the model's scripts wakes up (no registering, no grabbing)
                go = Instantiate(prefab, holder.transform);
                StripToVisual(go);
                go.transform.SetParent(null, false);
                Destroy(holder);
                var bounds = BoundsOf(go);
                float longest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (longest > 1e-4f) go.transform.localScale *= size / longest;
            }
            else
            {
                go = GameObject.CreatePrimitive(fallback);
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.localScale = fallbackScale ?? Vector3.one * size;
                Tint(go, fallbackColor);
            }
            go.name = "Performed " + (string.IsNullOrEmpty(name) ? "prop" : name);
            return go;
        }

        public static GameObject Shape(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Tint(go, color);
            return go;
        }

        public static void Tint(GameObject go, Color color)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) return;
            var m = new Material(shader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (color.a < 1f && m.HasProperty("_Surface")) { m.SetFloat("_Surface", 1); m.renderQueue = 3000; m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetInt("_SrcBlend", 5); m.SetInt("_DstBlend", 10); m.SetInt("_ZWrite", 0); }
            r.sharedMaterial = m;
        }

        /// <summary>Removes everything but the look: scripts, colliders, bodies, joints.</summary>
        public static void StripToVisual(GameObject go)
        {
            var scripts = go.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = scripts.Length - 1; i >= 0; i--) DestroyImmediate(scripts[i]);      // the last added first: it is the one that may depend on an earlier one
            foreach (var j in go.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var r in go.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(r);
        }

        public static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }
}
