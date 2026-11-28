using System.Collections.Generic;
using ProcSense.VR.UI.Kit;
using ProcSense.VR.UI.Theme;
using TMPro;
using UnityEngine;

namespace ProcSense.VR.Views
{
    /// <summary>
    /// Quest test 28 Nov 2026: "when setting the minutes to wait there is no option to write the minutes in the field". The headset has no system keyboard for the game's own text fields, so every
    /// free-text field of a form (the minutes to let pass, the name and date of birth on a call, a read-back, a note) opens this controller keyboard when it is pointed at and pressed. It stands
    /// just below the form, facing the eyes; the keys type into the field it was opened for, Done (or pressing outside) closes it. The sign-in screen keeps its own keyboard.
    /// </summary>
    public sealed class WorldKeyboard : MonoBehaviour
    {
        public const float Width = 940f, Height = 400f, Distance = .7f;

        public static WorldKeyboard Current { get; private set; }
        public TMP_InputField Field { get; private set; }
        public bool Shown => _canvas != null && _canvas.gameObject.activeSelf;

        private Canvas _canvas;
        private TMP_Text _preview;
        private bool _shift;
        private readonly List<KeyValuePair<UnityEngine.UI.Button, string>> _letters = new List<KeyValuePair<UnityEngine.UI.Button, string>>();

        /// <summary>Makes this field open the keyboard when it is selected (UiKit.Input calls it for every form field).</summary>
        public static void Attach(TMP_InputField field)
        {
            if (field == null) return;
            field.shouldHideSoftKeyboard = true;   // never a second (platform) keyboard
            field.shouldHideMobileInput = true;
            field.onSelect.AddListener(_ => Open(field));
        }

        public static WorldKeyboard Open(TMP_InputField field)
        {
            if (field == null) return null;
            if (Current == null) Current = new GameObject("Controller keyboard (forms)").AddComponent<WorldKeyboard>();
            Current.Show(field);
            return Current;
        }

        public static void CloseAll() { if (Current != null) Current.Hide(); }

        private void Build()
        {
            _canvas = ProcSense.VR.UI.Kit.Kit.Canvas("Form keyboard", transform, new Vector2(Width, Height), Distance);
            var t = _canvas.transform;
            ProcSense.VR.UI.Kit.Kit.Panel(t, "Back", Vector2.zero, new Vector2(Width, Height), GlassPanel.Style.Dark, null, 22);
            _preview = ProcSense.VR.UI.Kit.Kit.Text(t, "Typed", "", new Vector2(24, 10), new Vector2(Width - 48, 40), TextStyle.Body);
            _preview.alignment = TextAlignmentOptions.MidlineLeft;
            // every key has its own place (Quest test 29 Nov 2026: the marks were laid over the "l" key, so pressing l typed "/").
            // The marks the forms need sit at the ends of rows: dates ("4/3/1956"), read-backs ("potassium=6.6"), times ("14:30")
            foreach (var key in Layout())
            {
                string k = key.Key;
                var b = ProcSense.VR.UI.Kit.Kit.Button(t, k, key.Rect.position, key.Rect.size, ButtonKind.Secondary, null, () => Letter(k));
                b.name = "Key " + k;
                if (char.IsLetter(k[0])) _letters.Add(new KeyValuePair<UnityEngine.UI.Button, string>(b, k));
            }
            float y = Height - 72;
            ProcSense.VR.UI.Kit.Kit.Button(t, "Shift", new Vector2(24, y), new Vector2(120, 56), ButtonKind.Secondary, null, ToggleShift);
            ProcSense.VR.UI.Kit.Kit.Button(t, "Space", new Vector2(152, y), new Vector2(300, 56), ButtonKind.Secondary, null, () => Insert(" "));
            ProcSense.VR.UI.Kit.Kit.Button(t, "Delete", new Vector2(460, y), new Vector2(140, 56), ButtonKind.Secondary, null, Backspace);
            ProcSense.VR.UI.Kit.Kit.Button(t, "Clear", new Vector2(608, y), new Vector2(120, 56), ButtonKind.Secondary, null, Clear);
            ProcSense.VR.UI.Kit.Kit.Button(t, "Done", new Vector2(736, y), new Vector2(180, 56), ButtonKind.Primary, null, Hide);
        }

        public const float KeyPitch = 82f, KeyWidth = 76f, KeyHeight = 56f, RowPitch = 62f, FirstRow = 58f;
        public static readonly string[] Rows = { "1234567890", "qwertyuiop-", "asdfghjkl:/", "zxcvbnm,.=" };

        /// <summary>Where each typing key goes (top-left origin, pixels); rows are centred and no two keys overlap. Public for the layout test.</summary>
        public static List<(string Key, Rect Rect)> Layout()
        {
            var keys = new List<(string, Rect)>();
            for (int r = 0; r < Rows.Length; r++)
            {
                string row = Rows[r];
                float left = (Width - row.Length * KeyPitch) / 2 + (KeyPitch - KeyWidth) / 2;
                for (int c = 0; c < row.Length; c++)
                    keys.Add((row[c].ToString(), new Rect(left + c * KeyPitch, FirstRow + r * RowPitch, KeyWidth, KeyHeight)));
            }
            return keys;
        }

        public void Show(TMP_InputField field)
        {
            if (_canvas == null) Build();
            Field = field;
            _canvas.gameObject.SetActive(true);
            Place();
            Refresh();
        }

        public void Hide()
        {
            Field = null;
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        /// <summary>Below the form the field is on, a little nearer the eyes, turned like the form.</summary>
        private void Place()
        {
            if (Field == null) return;
            var form = Field.GetComponentInParent<Canvas>()?.rootCanvas;
            var head = Camera.main != null ? Camera.main.transform : null;
            Transform anchor = form != null ? form.transform : Field.transform;
            var rect = form != null ? (RectTransform)form.transform : null;
            float below = rect != null ? rect.rect.height * .5f * rect.lossyScale.y : .2f;
            var forward = anchor.forward;
            var pos = anchor.position - anchor.up * (below + .2f) - forward * .08f;
            var rot = head != null ? Quaternion.LookRotation((pos - head.position).normalized, Vector3.up) : anchor.rotation;
            _canvas.transform.SetPositionAndRotation(pos, rot);
        }

        private void Update()
        {
            if (!Shown) return;
            if (Field == null || !Field.isActiveAndEnabled || !Field.interactable) { Hide(); return; }   // the form closed or the step was taken
        }

        public void Letter(string k) => Insert(_shift ? k.ToUpperInvariant() : k);

        public void Insert(string s)
        {
            if (Field == null) return;
            string next = Field.text + s;
            if (Field.characterLimit > 0 && next.Length > Field.characterLimit) return;
            Field.text = next;   // onValueChanged: the form keeps the value
            if (_shift) ToggleShift();
            Refresh();
        }

        public void Backspace() { if (Field != null && Field.text.Length > 0) { Field.text = Field.text.Substring(0, Field.text.Length - 1); Refresh(); } }
        public void Clear() { if (Field != null) { Field.text = ""; Refresh(); } }

        private void ToggleShift()
        {
            _shift = !_shift;
            foreach (var kv in _letters) { var label = kv.Key.GetComponentInChildren<TMP_Text>(); if (label != null) label.text = _shift ? kv.Value.ToUpperInvariant() : kv.Value; }
        }

        private void Refresh() { if (_preview != null) _preview.text = Field == null ? "" : (Field.text.Length == 0 ? "<color=#9AA>type here…</color>" : Field.text); }

        private void OnDestroy() { if (Current == this) Current = null; }
    }
}
