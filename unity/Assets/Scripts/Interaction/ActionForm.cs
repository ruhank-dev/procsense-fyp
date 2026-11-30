using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.VR.Bridge;
using ProcSense.VR.UI.Kit;
using ProcSense.VR.UI.Tablet;
using ProcSense.VR.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProcSense.VR.Interaction
{
    /// <summary>
    /// A tablet form (content/ui/tablet.json) drawn inside a person's or a place's window (owner's request after the Quest test of 29 Nov 2026: "go to the patient, press on them, a window opens,
    /// do the work there"). Until now a row with a form sent the trainee back to the stand screen. The fields and the parameters they make are the tablet's own (choice, multi, flags, booleans,
    /// text, state), so the engine receives exactly what the stand screen would send. Send goes through the window's menu emitter.
    /// </summary>
    public sealed class ActionForm
    {
        public const int PerPage = 6;
        public const float RowHeight = 64f;

        public TabletEntry Entry { get; }
        public int Page { get; private set; }
        public int Pages => Mathf.Max(1, (_rows.Count + PerPage - 1) / PerPage);

        private sealed class Row
        {
            public TabletField Field;
            public TabletOption Item;
            public GameObject Root;
            public TMP_Text Value;
            public TMP_InputField Input;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly RectTransform _root;
        private readonly float _top, _width;
        private TMP_Text _pageLabel;

        /// <summary>Builds the form for this entry under <paramref name="parent"/>: its rows from <paramref name="top"/> down, the page arrows at <paramref name="bottom"/>.</summary>
        public ActionForm(TabletEntry entry, Transform parent, float top, float bottom, float width, Action send, Action cancel)
        {
            Entry = entry;
            _top = top; _width = width;
            var go = new GameObject("Form - " + entry.Label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            _root = (RectTransform)go.transform;
            _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(0, 1);
            _root.anchoredPosition = Vector2.zero;
            _root.sizeDelta = Vector2.zero;
            foreach (var f in entry.Fields)
            {
                if (f.Kind == "flags" || f.Kind == "booleans" || f.Kind == "multi") foreach (var item in f.Kind == "multi" ? f.Options : f.Items) AddRow(f, item);
                else AddRow(f, null);
            }
            foreach (var r in _rows) Default(r);
            float x = 24, w = width - 48;
            Kit.Button(_root, "Cancel", new Vector2(x, bottom), new Vector2(150, 64), ButtonKind.Secondary, null, cancel).name = "Button Form Cancel";
            Kit.Button(_root, "<", new Vector2(x + 162, bottom), new Vector2(64, 64), ButtonKind.Secondary, null, () => Turn(-1)).name = "Button Form Previous";
            _pageLabel = Kit.Text(_root, "Form page", "", new Vector2(x + 232, bottom), new Vector2(110, 64), TextStyle.Caption, UiTheme.Current.TextSecondary, TextAlignmentOptions.Center);
            Kit.Button(_root, ">", new Vector2(x + 348, bottom), new Vector2(64, 64), ButtonKind.Secondary, null, () => Turn(1)).name = "Button Form Next";
            Kit.Button(_root, "Send", new Vector2(x + w - 160, bottom), new Vector2(160, 64), ButtonKind.Primary, null, send).name = "Button Form Send";
            ShowPage();
        }

        public void Destroy() { if (_root != null) UnityEngine.Object.Destroy(_root.gameObject); }

        private static string Key(Row r) => r.Item == null ? r.Field.Key : r.Field.Key + "|" + r.Item.Value;

        private void AddRow(TabletField field, TabletOption item)
        {
            var go = new GameObject("Field - " + (item?.Label ?? field.Label), typeof(RectTransform));
            go.transform.SetParent(_root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.sizeDelta = new Vector2(_width, RowHeight);
            var row = new Row { Field = field, Item = item, Root = go };
            float x = 24, w = _width - 48;
            Kit.Text(rt, "Label", item?.Label ?? field.Label, new Vector2(x, 0), new Vector2(item != null ? w - 190 : 200, RowHeight - 8), TextStyle.Body, null, TextAlignmentOptions.MidlineLeft);
            if (field.Kind == "text")
            {
                row.Input = ProcSense.VR.Views.UiKit.Input(rt, new Vector2(x + 210, 6), new Vector2(w - 210, RowHeight - 16));
                row.Input.onValueChanged.AddListener(v => _values[Key(row)] = v);
            }
            else if (item != null)
            {
                var b = Kit.Button(rt, "No", new Vector2(x + w - 180, 2), new Vector2(180, RowHeight - 8), ButtonKind.Secondary, null, () => { _values[Key(row)] = Flip(row); Show(row); });
                row.Value = b.GetComponentInChildren<TMP_Text>(true);
            }
            else
            {
                Kit.Button(rt, "<", new Vector2(x + 210, 2), new Vector2(56, RowHeight - 8), ButtonKind.Secondary, null, () => Step(row, -1));
                row.Value = Kit.Text(rt, "Value", "", new Vector2(x + 270, 0), new Vector2(w - 270 - 60, RowHeight - 8), TextStyle.Body, null, TextAlignmentOptions.Center);
                Kit.Button(rt, ">", new Vector2(x + w - 56, 2), new Vector2(56, RowHeight - 8), ButtonKind.Secondary, null, () => Step(row, 1));
            }
            _rows.Add(row);
        }

        private IReadOnlyList<TabletOption> OptionsOf(TabletField f) =>
            f.Kind == "state" ? StateOptions(f).ToList() : f.Optional ? new[] { new TabletOption { Value = "", Label = "(not set)" } }.Concat(f.Options).ToList() : f.Options;

        private static IEnumerable<TabletOption> StateOptions(TabletField f)
        {
            var s = SimulationHost.Instance != null ? SimulationHost.Instance.Observable : null;
            if (s == null || f.Source != "investigations") return Enumerable.Empty<TabletOption>();
            return s.Investigations.Select(i => i.Test).Distinct().Select(t => new TabletOption { Value = t, Label = s.Investigations.First(i => i.Test == t).Label });
        }

        private void Default(Row r)
        {
            switch (r.Field.Kind)
            {
                case "flags": case "multi": _values[Key(r)] = "no"; break;
                case "booleans": _values[Key(r)] = "false"; break;
                case "text": _values[Key(r)] = ""; break;
                default: _values[Key(r)] = OptionsOf(r.Field).Select(o => o.Value).FirstOrDefault() ?? ""; break;
            }
            Show(r);
        }

        private string Flip(Row r) { string v = _values[Key(r)]; return r.Field.Kind == "booleans" ? (v == "true" ? "false" : "true") : (v == "yes" ? "no" : "yes"); }

        private void Step(Row r, int delta)
        {
            var options = OptionsOf(r.Field);
            if (options.Count == 0) return;
            int i = Mathf.Max(0, options.ToList().FindIndex(o => o.Value == _values[Key(r)]));
            _values[Key(r)] = options[(i + delta + options.Count) % options.Count].Value;
            Show(r);
        }

        private void Show(Row r)
        {
            string v = _values[Key(r)];
            if (r.Input != null) { if (r.Input.text != v) r.Input.SetTextWithoutNotify(v); return; }
            if (r.Item != null) { r.Value.text = v == "yes" || v == "true" ? "Yes" : "No"; return; }
            var options = OptionsOf(r.Field);
            r.Value.text = options.Where(o => o.Value == v).Select(o => o.Label).FirstOrDefault() ?? (options.Count == 0 ? "(none yet)" : "");
        }

        /// <summary>Puts an action's values in the fields (the QA run, and a filled-in form the guidance names).</summary>
        public void Set(IReadOnlyDictionary<string, string> values)
        {
            foreach (var r in _rows)
            {
                string key = Key(r);
                switch (r.Field.Kind)
                {
                    case "booleans": if (values.TryGetValue(r.Item.Value, out var b)) _values[key] = b; break;
                    case "flags": if (values.TryGetValue(r.Field.Key, out var flags)) _values[key] = flags.Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2 && p[0] == r.Item.Value).Select(p => p[1]).FirstOrDefault() ?? "no"; break;
                    case "multi": _values[key] = values.TryGetValue(r.Field.Key, out var many) && many.Split(',').Contains(r.Item.Value) ? "yes" : "no"; break;
                    default: if (values.TryGetValue(r.Field.Key, out var v)) _values[key] = v; break;
                }
                Show(r);
            }
        }

        /// <summary>The action's parameters now: the entry's fixed ones and the fields (the tablet's rule: an optional field left unset and an empty multi are not sent).</summary>
        public IReadOnlyDictionary<string, string> Params()
        {
            var p = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in Entry.Params) p[kv.Key] = kv.Value;
            foreach (var f in Entry.Fields)
            {
                var rows = _rows.Where(r => r.Field == f).ToList();
                if (rows.Count == 0) continue;
                switch (f.Kind)
                {
                    case "booleans": foreach (var r in rows) p[r.Item.Value] = _values[Key(r)]; break;
                    case "flags": p[f.Key] = string.Join(",", rows.Select(r => r.Item.Value + ":" + _values[Key(r)])); break;
                    case "multi": var chosen = rows.Where(r => _values[Key(r)] == "yes").Select(r => r.Item.Value).ToList(); if (chosen.Count > 0) p[f.Key] = string.Join(",", chosen); break;
                    default: var v = _values[Key(rows[0])]; if (!(f.Optional && v.Length == 0)) p[f.Key] = v; break;
                }
            }
            return p;
        }

        public void Turn(int delta) { Page = Mathf.Clamp(Page + delta, 0, Pages - 1); ShowPage(); }

        private void ShowPage()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].Root.SetActive(i / PerPage == Page);
                ((RectTransform)_rows[i].Root.transform).anchoredPosition = new Vector2(0, -(_top + i % PerPage * (RowHeight + 6)));
            }
            if (_pageLabel != null) _pageLabel.text = Pages > 1 ? (Page + 1) + " of " + Pages : "";
        }
    }
}
