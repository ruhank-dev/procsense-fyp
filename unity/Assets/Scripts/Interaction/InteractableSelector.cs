using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProcSense.VR.Interaction
{
    /// <summary>
    /// P3-CTX-03: choosing what to act on. Each hand's ray (the controller's interactor, or the camera in the Editor) is tested against the bounds of every <see cref="Interactable"/>; the
    /// nearest one under a ray is highlighted (a brighter tint through a property block on its own renderers: no extra pass, no outline mesh). The trigger opens its contextual panel, the
    /// trigger again or B (Escape on the keyboard) closes it; a hand within <see cref="PokeReach"/> of an entity picks it without the ray. Nothing happens while the hand holds something or the ray is
    /// on a panel, so grabbing and the menus keep working.
    /// </summary>
    public sealed class InteractableSelector : MonoBehaviour
    {
        public const float MaxDistance = 6f, PokeReach = .12f, Brighten = 1.35f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Color = Shader.PropertyToID("_Color");

        public Interactable Hovered { get; private set; }

        private InputAction _left, _right, _back;
        private readonly List<(Renderer r, MaterialPropertyBlock saved)> _lit = new List<(Renderer, MaterialPropertyBlock)>();
        private readonly List<(Transform t, bool left)> _hands = new List<(Transform, bool)>();
        private float _nextHandScan;

        private void OnEnable()
        {
            _left = new InputAction("context select left", InputActionType.Button, "<XRController>{LeftHand}/{TriggerButton}");
            _right = new InputAction("context select right", InputActionType.Button, "<XRController>{RightHand}/{TriggerButton}");
            _right.AddBinding("<Mouse>/rightButton");
            _back = new InputAction("context back", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
            _back.AddBinding("<XRController>{LeftHand}/secondaryButton");
            _back.AddBinding("<Keyboard>/escape");
            _left.Enable(); _right.Enable(); _back.Enable();
        }

        private void OnDisable()
        {
            _left?.Dispose(); _right?.Dispose(); _back?.Dispose();
            SetHover(null);
        }

        /// <summary>The nearest interactable whose bounds the ray enters within <see cref="MaxDistance"/>, or null.</summary>
        public static Interactable Pick(Ray ray, IEnumerable<Interactable> all, out float distance)
        {
            // Quest test 30 Nov 2026: picking the box the ray entered first chose the patient (her box reaches past her body) when the trainee pointed past her at the monitor, and
            // the theatre team's group when they pointed at the anaesthetist inside it. Among the boxes the ray passes through, the one pointed at is the one whose centre is nearest the ray,
            // measured against its size (0 = straight at its centre, 1 = its edge); a person nested inside a group the ray also meets wins over the group.
            // Quest test 1 Dec 2026: hitboxes. Each entity's parts have their own box that turns with it (Interactable.Hitboxes); the first one the ray touches is the one pointed at. A wall
            // or door more than 0.6 m before it blocks it (reception was picked through the bay wall); furniture right by a person (the doctor's desk) does not. A person nested in a
            // group the ray touches at about the same place wins over the group (the anaesthetist in the theatre team).
            Interactable best = null; distance = MaxDistance;
            var hits = new List<(Interactable i, float d)>();
            foreach (var i in all)
            {
                if (i == null || !i.isActiveAndEnabled) continue;
                if (!i.RayHits(ray, out float d) || d > MaxDistance) continue;
                hits.Add((i, d));
                if (d < distance) { distance = d; best = i; }
            }
            if (best == null) return null;
            foreach (var (i, d) in hits)
                if (i != best && i.transform.IsChildOf(best.transform) && d - distance < .15f) { best = i; distance = d; }
            foreach (var wall in Physics.RaycastAll(ray, distance, ~0, QueryTriggerInteraction.Ignore))
                if (wall.distance < distance - .6f && !wall.transform.IsChildOf(best.transform) && wall.collider.bounds.size.y > 1.6f)   // walls and doors are tall; a bed or a desk is not
                    return null;
            return best;
        }

        private static float Volume(Bounds b) => Mathf.Max(1e-6f, b.size.x * b.size.y * b.size.z);

        /// <summary>An interactable within reach of a hand (poke selection at arm's length), or null.</summary>
        public static Interactable Poke(Vector3 hand, IEnumerable<Interactable> all)
        {
            Interactable best = null; float bestD = PokeReach;
            foreach (var i in all)
            {
                if (i == null || !i.isActiveAndEnabled || !Bounds(i, out var b)) continue;
                float d = Mathf.Sqrt(b.SqrDistance(hand));
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public static bool Bounds(Interactable i, out Bounds b)
        {
            b = default; bool any = false;
            foreach (var r in i.Highlight)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>Highlights one entity (or none): its renderers drawn a little brighter until the hover moves on.</summary>
        public void SetHover(Interactable i)
        {
            if (i == Hovered) return;
            foreach (var (r, saved) in _lit) if (r != null) r.SetPropertyBlock(saved);
            _lit.Clear();
            Hovered = i;
            if (i == null) return;
            foreach (var r in i.Highlight)
            {
                if (r == null) continue;
                var saved = new MaterialPropertyBlock();
                r.GetPropertyBlock(saved);
                _lit.Add((r, saved));
                var lit = new MaterialPropertyBlock();
                r.GetPropertyBlock(lit);
                var m = r.sharedMaterial;
                if (m == null) continue;
                if (m.HasProperty(BaseColor)) lit.SetColor(BaseColor, m.GetColor(BaseColor) * Brighten);
                if (m.HasProperty(Color)) lit.SetColor(Color, m.GetColor(Color) * Brighten);
                r.SetPropertyBlock(lit);
            }
        }

        /// <summary>A trigger from this ray (or hand position): the entity under it opens, or the open panel's entity closes.</summary>
        public ContextPanel Select(Ray ray, Vector3? hand = null)
        {
            // Quest test 30 Nov 2026 (the doctor's window would not open): at the bedside the hand is inside the patient's box, so "touching" the patient won over what the ray pointed at
            // (the monitor, the doctor across the bed). What is pointed at decides; a touch only counts when the ray points at nothing.
            var target = Pick(ray, Interactable.All, out _) ?? (hand.HasValue ? Poke(hand.Value, Interactable.All) : null);
            if (target == null) return null;
            return ContextPanel.Toggle(target);
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextHandScan) { _nextHandScan = Time.unscaledTime + 2f; ScanHands(); }
            Interactable hover = null;
            foreach (var (t, left) in _hands)
            {
                if (t == null) continue;
                var h = Pick(new Ray(t.position, t.forward), Interactable.All, out float at);
                if (h == null || Busy(t, at)) continue;
                hover = h;
                var press = left ? _left : _right;
                if (press != null && press.WasPressedThisFrame()) Select(new Ray(t.position, t.forward), t.position);
            }
            if (_hands.Count == 0)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    var ray = Mouse.current != null ? cam.ScreenPointToRay(Mouse.current.position.ReadValue()) : new Ray(cam.transform.position, cam.transform.forward);
                    hover = Pick(ray, Interactable.All, out _);
                    if (_right.WasPressedThisFrame()) Select(ray);
                }
            }
            SetHover(hover);
            if (_back.WasPressedThisFrame() && ContextPanel.Open != null) ContextPanel.Open.Close();
        }

        // the ray interactors of the rig, by hand; a hand that is holding something or pointing at a panel does not select
        private void ScanHands()
        {
            _hands.Clear();
            foreach (var i in FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor>(FindObjectsSortMode.None))
            {
                if (!(i is UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor) && !(i is UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor)) continue;
                _hands.Add((i.transform, i.handedness == UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Left));
            }
        }

        /// <summary>
        /// True when this hand should not select the entity <paramref name="entityAt"/> metres down its ray: it holds something, or it is on a menu control (a button, a field, a slider) nearer
        /// than the entity. Quest test 28 Nov 2026: any canvas on the way counted, even a read-only one (the guidance line under the eyes), so pointing down at the patient did nothing.
        /// </summary>
        public static bool Busy(Transform hand, float entityAt = float.MaxValue)
        {
            var i = hand.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInputInteractor>();
            if (i == null) return false;
            if (i.hasSelection) return true;
            if (!(i is UnityEngine.XR.Interaction.Toolkit.UI.IUIInteractor ui) || !ui.TryGetUIModel(out var model)) return false;
            var hit = model.currentRaycast;
            // Quest test 30 Nov 2026: "I press Introduce yourself in the patient's window and nothing happens". At the bedside the hand is inside the patient's selection box, so the entity
            // was "nearer" than the button (distance 0): the trigger toggled the patient's window shut before the button saw the click. A ray on a button, field or slider always belongs to it.
            // Quest test 30 Nov 2026 (later): that made a button far behind a person (a screen behind the doctor) block the doctor too. The button wins when it is in the open window, nearer
            // than the person, or the hand is inside the person's selection box (distance 0).
            if (!OnControl(hit.gameObject)) return false;
            bool inOpenWindow = ContextPanel.Open != null && hit.gameObject.transform.IsChildOf(ContextPanel.Open.transform);
            bool onMenuCard = hit.gameObject.GetComponentInParent<ProcSense.VR.Flow.FlowPanel>() != null;
            return ButtonWins(inOpenWindow, onMenuCard, hit.distance, entityAt);
        }

        /// <summary>
        /// Whether a button under the ray takes the trigger instead of the entity. Quest test 8 Dec 2026: the consent card stood half inside the patient, so her box was nearer than
        /// "Agree" and the trigger opened her window; a button on the menu card (login, consent, menus) always wins, like one in the open window.
        /// </summary>
        public static bool ButtonWins(bool inOpenWindow, bool onMenuCard, float buttonAt, float entityAt) =>
            inOpenWindow || onMenuCard || buttonAt <= entityAt || entityAt < .05f;

        /// <summary>True for a UI object that does something when pressed (a Selectable or inside one); a panel's background or a label is not.</summary>
        public static bool OnControl(GameObject ui) =>
            ui != null && ui.GetComponentInParent<UnityEngine.UI.Selectable>() != null;
    }
}
