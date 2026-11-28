using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProcSense.VR.Views
{
    /// <summary>
    /// Small helpers that build greybox UI in code (world-space panels, labels, buttons). Building it in code keeps scenes free of
    /// hand-wired references; the real art pass replaces these panels later (plan: greybox first).
    /// </summary>
    public static class UiKit
    {
        public static readonly Color PanelColor = new Color(0.08f, 0.10f, 0.15f, 0.96f);
        public static readonly Color ButtonColor = new Color(0.16f, 0.36f, 0.58f, 1f);
        public static readonly Color ButtonDisabledColor = new Color(0.24f, 0.26f, 0.30f, 1f);
        public static readonly Color TextColor = new Color(0.93f, 0.95f, 0.98f, 1f);
        public static readonly Color DimTextColor = new Color(0.62f, 0.67f, 0.74f, 1f);
        public static readonly Color WarnColor = new Color(1f, 0.78f, 0.30f, 1f);
        /// <summary>The colour of the flat background left over the glass (P3-UIX-05): clear.</summary>
        public static readonly Color Clear = new Color(PanelColor.r, PanelColor.g, PanelColor.b, 0f);

        /// <summary>Raised for every canvas made here; the XR layer uses it to add its pointer raycaster.</summary>
        public static event Action<Canvas> CanvasCreated;

        /// <summary>Raises <see cref="CanvasCreated"/> for a canvas made elsewhere (the P3 component kit), so the XR layer adds its pointer raycaster to it too.</summary>
        public static void Announce(Canvas canvas) => CanvasCreated?.Invoke(canvas);

        public static Canvas WorldCanvas(string name, Transform parent, Vector2 sizePixels, float metresPerPixel)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = sizePixels;
            rect.localScale = Vector3.one * metresPerPixel;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 8f;
            go.AddComponent<GraphicRaycaster>();
            // P3-UIX-05: every UiKit panel sits on the kit's frosted glass (rounded, rimmed); the old flat "Background" stays on top of it, clear, so views that colour it (the notice chip) still can
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var glass = ProcSense.VR.UI.Theme.GlassPanel.Add(go.transform, "Glass", Vector2.zero, sizePixels);
            glass.Radius = Mathf.Min(ProcSense.VR.UI.Theme.UiTheme.Current.Radius, Mathf.Min(sizePixels.x, sizePixels.y) / 4f);
            Panel(go.transform, "Background", Vector2.zero, sizePixels, Clear);
            ProcSense.VR.UI.Accessibility.AccessibleCanvas.Attach(canvas, metresPerPixel);   // the viewer's panel size (p0-vr-interaction-ui-s10)
            CanvasCreated?.Invoke(canvas);
            return canvas;
        }

        /// <summary>Positions use the top-left corner of the parent as origin, y growing downwards (like a web page).</summary>
        public static RectTransform Panel(Transform parent, string name, Vector2 topLeft, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            go.GetComponent<Image>().raycastTarget = false;
            return Place((RectTransform)go.transform, topLeft, size);
        }

        public static TMP_Text Label(Transform parent, string name, string text, Vector2 topLeft, Vector2 size, float fontSize,
                                     TextAlignmentOptions align = TextAlignmentOptions.TopLeft, Color? color = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var label = go.AddComponent<TextMeshProUGUI>();
            label.text = text;
            // never below the readable floor for where the panel is read (p0-vr-interaction-ui-s10: 24 headset pixels)
            var readable = parent.GetComponentInParent<ProcSense.VR.UI.Accessibility.AccessibleCanvas>(true);
            label.fontSize = readable != null ? Mathf.Max(fontSize, readable.MinFontSize) : fontSize;
            // clinical panels (EMR tablet, EMR, monitor, menu) share one slightly dilated SDF material so strokes survive the 0.8 eye buffer (ClinicalText)
            if (readable != null && readable.Clinical)
            {
                if (label.font == null) label.font = TMP_Settings.defaultFontAsset;   // a label under an inactive parent has not run Awake yet
                var sharp = ProcSense.VR.UI.Accessibility.ClinicalText.SharpMaterial(label.font);
                if (sharp != null) label.fontSharedMaterial = sharp;
            }
            label.alignment = align;
            label.color = color ?? TextColor;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            Place((RectTransform)go.transform, topLeft, size);
            return label;
        }

        public static Button MakeButton(Transform parent, string label, Vector2 topLeft, Vector2 size, float fontSize = 24f)
        {
            var go = new GameObject("Button - " + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0f);                     // still the hit area of the button; the look is the glass below (P3-UIX-05)
            Place((RectTransform)go.transform, topLeft, size);
            var glass = ProcSense.VR.UI.Theme.GlassPanel.Add(go.transform, "Glass", Vector2.zero, size, ProcSense.VR.UI.Theme.GlassPanel.Style.Solid);
            glass.Radius = Mathf.Min(14f, size.y / 2f);
            var stretch = glass.rectTransform;                             // follows the button when a view resizes it
            stretch.anchorMin = Vector2.zero; stretch.anchorMax = Vector2.one; stretch.pivot = new Vector2(.5f, .5f); stretch.offsetMin = stretch.offsetMax = Vector2.zero;
            var button = go.GetComponent<Button>();
            button.targetGraphic = glass;
            var colors = button.colors;
            colors.normalColor = ButtonColor;
            colors.highlightedColor = ButtonColor * 1.25f;
            colors.pressedColor = ButtonColor * 0.8f;
            colors.disabledColor = ButtonDisabledColor;
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            Place((RectTransform)go.transform, topLeft, size);
            var text = Label(go.transform, "Label", label, new Vector2(8, 0), size - new Vector2(16, 0), fontSize, TextAlignmentOptions.Center);
            text.verticalAlignment = VerticalAlignmentOptions.Middle;
            return button;
        }

        /// <summary>A one-line text field (a tablet form's free text, the note after a critical result).</summary>
        public static TMP_InputField Input(Transform parent, Vector2 topLeft, Vector2 size)
        {
            var go = new GameObject("Input", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.20f, 0.24f, 0.32f, 1f);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(topLeft.x, -topLeft.y);
            rect.sizeDelta = size;
            var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(go.transform, false);
            var areaRect = (RectTransform)area.transform;
            areaRect.anchorMin = Vector2.zero; areaRect.anchorMax = Vector2.one; areaRect.offsetMin = new Vector2(8, 4); areaRect.offsetMax = new Vector2(-8, -4);
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(area.transform, false);
            var textRect = (RectTransform)text.transform;
            textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one; textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            text.fontSize = 17; text.color = TextColor; text.alignment = TextAlignmentOptions.MidlineLeft;
            var input = go.AddComponent<TMP_InputField>();
            input.textViewport = areaRect;
            input.textComponent = text;
            if (Application.isPlaying) WorldKeyboard.Attach(input);   // the headset has no keyboard of its own for these (Quest test 28 Nov: the minutes could not be typed)
            return input;
        }

        private static RectTransform Place(RectTransform rect, Vector2 topLeft, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(topLeft.x, -topLeft.y);
            rect.sizeDelta = size;
            return rect;
        }
    }
}
