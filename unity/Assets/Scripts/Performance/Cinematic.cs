using System.Collections;
using ProcSense.VR.UI.Kit;
using ProcSense.VR.UI.Theme;
using TMPro;
using UnityEngine;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// The cinematic layer shared by the performances: soft black bars at the top and bottom of the view while a conversation or decision plays (they slide in and out; the middle of the view stays free, so
    /// nothing moves the trainee's head), and a decision card. Head-locked only while shown, and only at the edges, which is comfortable in a headset.
    /// </summary>
    public static class Cinematic
    {
        private static Canvas _bars;
        private static RectTransform _top, _bottom;
        private static float _shown;
        private const float W = 6000, H = 1000, Bar = 150;     // wider than any headset's field of view at 0.6 m, so the bars run past both edges

        public static bool BarsShown => _bars != null && _shown > .01f;

        private static void Build(Transform head)
        {
            if (_bars != null) { if (_bars.transform.parent != head) _bars.transform.SetParent(head, false); return; }
            _bars = Kit.Canvas("Cinematic bars", head, new Vector2(W, H), .6f);
            _bars.transform.localPosition = new Vector3(0, 0, .6f);
            _bars.transform.localRotation = Quaternion.identity;
            _bars.sortingOrder = 50;
            Object.Destroy(_bars.GetComponent<UnityEngine.UI.GraphicRaycaster>());     // the bars never take a click
            _top = (RectTransform)Kit.Panel(_bars.transform, "Top bar", new Vector2(0, -Bar), new Vector2(W, Bar), GlassPanel.Style.Dark, new Color(0, 0, 0, .88f), 0).transform;
            _bottom = (RectTransform)Kit.Panel(_bars.transform, "Bottom bar", new Vector2(0, H), new Vector2(W, Bar), GlassPanel.Style.Dark, new Color(0, 0, 0, .88f), 0).transform;
        }

        /// <summary>Slides the bars in (true) or out (false).</summary>
        public static IEnumerator Bars(Transform head, bool show, float seconds = .45f)
        {
            if (head == null) yield break;
            Build(head);
            float from = _shown, to = show ? 1f : 0f;
            for (float s = 0; s < seconds; s += Time.deltaTime)
            {
                Set(Mathf.SmoothStep(from, to, s / seconds));
                yield return null;
            }
            Set(to);
        }

        private static void Set(float k)
        {
            _shown = k;
            if (_bars == null) return;
            _top.anchoredPosition = new Vector2(0, Bar - k * Bar);
            _bottom.anchoredPosition = new Vector2(0, -(H - k * Bar));
            _bars.enabled = k > .01f;
        }

        /// <summary>A decision shown as a cinematic title card: bars in, the decision in large type, bars out.</summary>
        public static IEnumerator DecisionCard(string title, Transform head)
        {
            yield return Bars(head, true);
            var card = Kit.Canvas("Decision card", null, new Vector2(900, 220), 1.2f);
            var at = head.position + new Vector3(head.forward.x, 0, head.forward.z).normalized * 1.2f + Vector3.up * .05f;
            card.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - head.position));
            Kit.Panel(card.transform, "Background", Vector2.zero, new Vector2(900, 220));
            Kit.Text(card.transform, "Kicker", "DECISION", new Vector2(40, 30), new Vector2(820, 40), TextStyle.Caption, UiTheme.Current.HintText, TextAlignmentOptions.Center);
            var text = Kit.Text(card.transform, "Title", title, new Vector2(40, 80), new Vector2(820, 100), TextStyle.Title, null, TextAlignmentOptions.Center);
            var group = card.gameObject.AddComponent<CanvasGroup>();
            for (float s = 0; s < .4f; s += Time.deltaTime) { group.alpha = s / .4f; yield return null; }
            group.alpha = 1;
            yield return new WaitForSeconds(2.2f);
            for (float s = 0; s < .4f; s += Time.deltaTime) { group.alpha = 1 - s / .4f; yield return null; }
            Object.Destroy(card.gameObject);
            if (!ConversationScene.IsOpen) yield return Bars(head, false);
        }
    }

    /// <summary>A short line under the action while it is performed ("Taking blood").</summary>
    public sealed class Caption
    {
        private Canvas _canvas;

        public static Caption Show(string text, Transform head)
        {
            if (string.IsNullOrEmpty(text) || head == null) return null;
            var c = new Caption { _canvas = Kit.Canvas("Action caption", null, new Vector2(560, 72), .9f) };
            var at = head.position + new Vector3(head.forward.x, 0, head.forward.z).normalized * .9f - Vector3.up * .38f;
            c._canvas.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - head.position));
            Kit.Panel(c._canvas.transform, "Background", Vector2.zero, new Vector2(560, 72));
            Kit.Text(c._canvas.transform, "Text", text, new Vector2(20, 14), new Vector2(520, 44), TextStyle.Body, null, TextAlignmentOptions.Center);
            Object.Destroy(c._canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>());
            return c;
        }

        public void Hide() { if (_canvas != null) Object.Destroy(_canvas.gameObject); }
    }
}
