using ProcSense.VR.Views;
using TMPro;
using UnityEngine;

namespace ProcSense.VR.Boot
{
    /// <summary>
    /// P3-MNU-06: the loading screen. A glass card with a title, a bar fed by the real async loads, the percentage and a tip line. It floats in front of whichever camera is live
    /// (the login rig, then the application rig), eases after the head (comfort-safe: no camera motion), and is gone the moment the load is: it never outlasts the load.
    /// </summary>
    public sealed class LoadingCard : MonoBehaviour
    {
        public const float Distance = 1.6f;
        public const float TipSeconds = 4f;
        public static readonly string[] Tips =
        {
            "Check the wristband against the notes before anything else.",
            "Point at a person or a piece of equipment and pull the trigger to see what you can do.",
            "Attach the SpO2 probe first: pulse and saturation then show live on the monitor.",
            "Hold the talk button and speak, or use the stand screen: both do the same thing.",
            "The WHO Time Out is the end of the case: hand the patient over at the theatre desk.",
        };

        public static LoadingCard Current { get; private set; }
        public float Progress { get; private set; }
        public string Title => _title != null ? _title.text : "";
        public string Percent => _percent != null ? _percent.text : "";
        public string Tip => _tip != null ? _tip.text : "";

        private const float BarWidth = 500f;
        private TMP_Text _title, _percent, _tip;
        private RectTransform _fill;
        private Canvas _canvas;
        private int _tipIndex;
        private float _tipAt;

        /// <summary>Shows the card (or retitles the one already showing) and returns it.</summary>
        public static LoadingCard Show(string title)
        {
            if (Current == null)
            {
                var go = new GameObject("Loading card");
                if (Application.isPlaying) DontDestroyOnLoad(go);
                Current = go.AddComponent<LoadingCard>();
                Current.Build();
            }
            Current._title.text = title;
            Current.Set(0f);
            Current.Follow(true);
            return Current;
        }

        /// <summary>Removes the card. Safe when none is showing.</summary>
        public static void Hide()
        {
            if (Current == null) return;
            if (Application.isPlaying) Destroy(Current.gameObject); else DestroyImmediate(Current.gameObject);
            Current = null;
        }

        /// <summary>Sets the bar, 0 to 1. It never moves backwards (several loads report one after another).</summary>
        public void Set(float progress)
        {
            Progress = Mathf.Max(Progress, Mathf.Clamp01(progress));
            if (progress <= 0f) Progress = 0f;
            _fill.sizeDelta = new Vector2(BarWidth * Progress, _fill.sizeDelta.y);
            _percent.text = Mathf.RoundToInt(Progress * 100f) + "%";
        }

        private void Build()
        {
            _canvas = UiKit.WorldCanvas("Loading", transform, new Vector2(560, 220), 0.0012f);
            var c = _canvas.transform;
            _title = UiKit.Label(c, "Title", "", new Vector2(30, 24), new Vector2(500, 50), 32, TextAlignmentOptions.Left, UiKit.TextColor);
            UiKit.Panel(c, "Track", new Vector2(30, 92), new Vector2(BarWidth, 14), new Color(1f, 1f, 1f, .12f));
            _fill = UiKit.Panel(c, "Fill", new Vector2(30, 92), new Vector2(0, 14), UiKit.ButtonColor);
            _percent = UiKit.Label(c, "Percent", "0%", new Vector2(430, 112), new Vector2(100, 30), 22, TextAlignmentOptions.Right, UiKit.DimTextColor);
            _tip = UiKit.Label(c, "Tip", Tips[0], new Vector2(30, 146), new Vector2(500, 60), 20, TextAlignmentOptions.TopLeft, UiKit.DimTextColor);
            _tipAt = Time.unscaledTime;
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime - _tipAt >= TipSeconds) { _tipIndex = (_tipIndex + 1) % Tips.Length; _tip.text = Tips[_tipIndex]; _tipAt = Time.unscaledTime; }
            Follow(false);
        }

        /// <summary>Keeps the card level in front of the live camera; snaps when asked (first frame, a new camera), eases otherwise.</summary>
        private void Follow(bool snap)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = cam.transform.up;
            forward.Normalize();
            var target = cam.transform.position + forward * Distance;
            var rotation = Quaternion.LookRotation(forward);
            bool far = Vector3.Distance(transform.position, target) > 3f;
            float t = snap || far ? 1f : 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, target, t), Quaternion.Slerp(transform.rotation, rotation, t));
        }

        private void OnDestroy() { if (Current == this) Current = null; }
    }
}
