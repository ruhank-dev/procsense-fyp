using UnityEngine;

namespace ProcSense.VR.UI.Theme
{
    /// <summary>
    /// A world-space panel is drawn only from its front (Quest test 23 Nov: the EMR panel seen from behind showed mirrored text). UI is drawn from both sides, so from behind a panel shows its
    /// words backwards; this hides the canvas while the eyes are behind it and shows it again when they come round. It re-enables only a canvas it hid itself, so code that hides a panel on
    /// purpose (the pause menu, the voice banner) is never overruled. Kit.Canvas and UiKit.WorldCanvas add it to every panel.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FrontOnly : MonoBehaviour
    {
        /// <summary>How far behind the panel's plane the eyes may be (metres) before it hides: a little slack so a panel seen edge-on does not flicker.</summary>
        public const float Slack = .02f;

        public bool HiddenByFacing { get; private set; }
        public System.Func<Transform> Eyes = () => Camera.main != null ? Camera.main.transform : null;

        private Canvas _canvas;

        /// <summary>True when a viewer at <paramref name="eyes"/> sees the front of a canvas at <paramref name="panel"/> (a canvas is read looking along its +Z).</summary>
        public static bool SeesFront(Transform panel, Vector3 eyes) => Vector3.Dot(panel.forward, panel.position - eyes) > -Slack;

        private void Awake() => _canvas = GetComponent<Canvas>();

        /// <summary>Hides or shows the canvas for the current eyes (LateUpdate calls it; tests call it directly).</summary>
        public void Step()
        {
            if (_canvas == null) _canvas = GetComponent<Canvas>();
            if (_canvas == null) return;
            var eyes = Eyes?.Invoke();
            if (eyes == null) return;
            bool front = SeesFront(transform, eyes.position);
            if (!front && _canvas.enabled) { _canvas.enabled = false; HiddenByFacing = true; }
            else if (front && HiddenByFacing) { HiddenByFacing = false; _canvas.enabled = true; }
        }

        private void LateUpdate() => Step();

        private void OnDisable() { if (HiddenByFacing && _canvas != null) { _canvas.enabled = true; HiddenByFacing = false; } }
    }

    /// <summary>
    /// Gives every world-space canvas in the running app a <see cref="FrontOnly"/> (once a second, for canvases made after a room loads), so panels from prefabs and scenes are covered without
    /// changing those assets. Canvases on the head (the transition veil) and screen-space ones are left alone.
    /// </summary>
    public sealed class FrontOnlyScanner : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Make()
        {
            var go = new GameObject("Front-only panels");
            DontDestroyOnLoad(go);
            go.AddComponent<FrontOnlyScanner>();
        }

        private float _next;

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;
            Scan();
        }

        /// <summary>Adds the component where it is missing; returns how many it added.</summary>
        public static int Scan()
        {
            var cam = Camera.main != null ? Camera.main.transform : null;
            int n = 0;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c.renderMode != RenderMode.WorldSpace || !c.isRootCanvas || c.GetComponent<FrontOnly>() != null) continue;
                if (cam != null && c.transform.IsChildOf(cam)) continue;
                c.gameObject.AddComponent<FrontOnly>();
                n++;
            }
            return n;
        }
    }
}
