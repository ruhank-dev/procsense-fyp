using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ProcSense.VR.UI.Kit
{
    /// <summary>
    /// Quest test 28 Nov 2026: "let me move the menus myself with the grip". Point a controller at a menu, hold the grip button and move the hand: the menu comes along at the same distance on the
    /// ray, turned to face the eyes; let go to leave it there. A menu moved by hand stays where it was put (the game only places it again for a new phase or when the trainee goes to another room).
    /// The mouse in the Editor: hold the middle button over a menu.
    /// </summary>
    public sealed class PanelGrab : MonoBehaviour
    {
        /// <summary>What moves; this object when not set.</summary>
        public Transform Root;
        public Func<Transform> HeadSource = () => Camera.main != null ? Camera.main.transform : null;

        public bool Held => _hand != null || _mouse;
        /// <summary>True once the trainee has put this menu somewhere by hand.</summary>
        public bool MovedByHand { get; set; }
        public event Action Released;

        private static InputAction _left, _right, _mouseGrab;
        private static int _users;
        private static readonly List<IUIInteractor> Rays = new List<IUIInteractor>();
        private static float _nextScan;
        private static int _grabbedFrame = -1;   // one grip moves one menu, not every menu the ray crosses

        private Transform _hand;
        private bool _mouse;
        private float _distance;
        private Vector3 _offset;   // from the ray's hit point to the root, in the root's own space at the grab

        private Transform Moving => Root != null ? Root : transform;

        private void OnEnable()
        {
            if (_users++ == 0)
            {
                _left = new InputAction("menu grab left", InputActionType.Button, "<XRController>{LeftHand}/{GripButton}");
                _right = new InputAction("menu grab right", InputActionType.Button, "<XRController>{RightHand}/{GripButton}");
                _mouseGrab = new InputAction("menu grab mouse", InputActionType.Button, "<Mouse>/middleButton");
                _left.Enable(); _right.Enable(); _mouseGrab.Enable();
            }
        }

        private void OnDisable()
        {
            _hand = null; _mouse = false;
            if (--_users == 0) { _left?.Dispose(); _right?.Dispose(); _mouseGrab?.Dispose(); _left = _right = _mouseGrab = null; }
        }

        private static void Scan()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 2f;
            Rays.Clear();
            foreach (var i in FindObjectsByType<XRBaseInputInteractor>(FindObjectsSortMode.None))
                if (i is IUIInteractor ui && (i is XRRayInteractor || i is NearFarInteractor)) Rays.Add(ui);
        }

        /// <summary>
        /// True when this ray is on one of this menu's canvases now: on one of its controls, or anywhere on the card (the glass background takes no rays, so a test in the simulator found
        /// the middle of the card could not be grabbed), unless the ray is on another menu's control nearer than the card.
        /// </summary>
        private bool OnThis(IUIInteractor ray, Ray line, out float distance)
        {
            distance = 0;
            bool model = ray.TryGetUIModel(out var m);
            var hit = model ? m.currentRaycast : default;
            if (hit.gameObject != null && hit.gameObject.transform.IsChildOf(Moving)) { distance = hit.distance; return true; }
            if (!OnCard(line, out distance)) return false;
            return hit.gameObject == null || hit.distance > distance;
        }

        /// <summary>True when the ray meets one of this menu's canvases inside its rectangle (from the front); the distance to the nearest.</summary>
        public bool OnCard(Ray ray, out float distance)
        {
            distance = float.MaxValue;
            foreach (var c in Moving.GetComponentsInChildren<Canvas>())
            {
                if (!c.isRootCanvas || !c.gameObject.activeInHierarchy) continue;
                var plane = new Plane(-c.transform.forward, c.transform.position);
                if (!plane.Raycast(ray, out float d) || d >= distance) continue;
                var local = c.transform.InverseTransformPoint(ray.GetPoint(d));
                if (((RectTransform)c.transform).rect.Contains(new Vector2(local.x, local.y))) distance = d;
            }
            return distance < float.MaxValue;
        }

        private void Update()
        {
            var head = HeadSource?.Invoke();
            if (_hand != null)
            {
                var press = Hand(_hand);
                if (press == null || !press.IsPressed()) { Drop(); return; }
                Follow(new Ray(_hand.position, _hand.forward), head);
                return;
            }
            if (_mouse)
            {
                if (_mouseGrab == null || !_mouseGrab.IsPressed() || Camera.main == null || Mouse.current == null) { Drop(); return; }
                Follow(Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue()), head);
                return;
            }
            Scan();
            foreach (var ray in Rays)
            {
                var mb = ray as MonoBehaviour;
                if (mb == null || !mb.isActiveAndEnabled) continue;
                var press = Hand(mb.transform, ray);
                var line = new Ray(mb.transform.position, mb.transform.forward);
                if (press == null || !press.WasPressedThisFrame() || _grabbedFrame == Time.frameCount || !OnThis(ray, line, out float d)) continue;
                Grab(mb.transform, line, d);
                return;
            }
            if (_mouseGrab != null && _mouseGrab.WasPressedThisFrame() && Camera.main != null && Mouse.current != null)
            {
                var ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
                if (OnCard(ray, out float d)) { _mouse = true; Begin(ray, d); }
            }
        }

        private InputAction Hand(Transform hand, IUIInteractor ray = null)
        {
            var i = ray as XRBaseInputInteractor; if (i == null) i = hand.GetComponent<XRBaseInputInteractor>();
            if (i == null) return null;
            return i.handedness == InteractorHandedness.Left ? _left : _right;
        }

        /// <summary>Starts moving the menu with this hand (tests call it directly).</summary>
        public void Grab(Transform hand, Ray ray, float distance)
        {
            _hand = hand;
            _grabbedFrame = Time.frameCount;
            Begin(ray, distance);
        }

        private void Begin(Ray ray, float distance)
        {
            _distance = Mathf.Clamp(distance, .3f, 4f);
            _offset = Quaternion.Inverse(Moving.rotation) * (Moving.position - ray.GetPoint(_distance));
        }

        /// <summary>Puts the menu on the ray at the grabbed distance, facing the eyes, upright.</summary>
        public void Follow(Ray ray, Transform head)
        {
            var point = ray.GetPoint(_distance);
            var look = head != null ? point - head.position : ray.direction;
            if (look.sqrMagnitude < 1e-4f) look = ray.direction;
            var rot = Quaternion.LookRotation(look.normalized, Vector3.up);
            Moving.SetPositionAndRotation(point + rot * _offset, rot);
            MovedByHand = true;
        }

        public void Drop()
        {
            bool was = Held;
            _hand = null; _mouse = false;
            if (was) Released?.Invoke();
        }
    }
}
