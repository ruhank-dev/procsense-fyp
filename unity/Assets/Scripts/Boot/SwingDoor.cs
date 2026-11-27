using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace ProcSense.VR.Boot
{
    /// <summary>A hand-driven hinge. Only the handles are selectable; the leaf remains solid.</summary>
    [RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public sealed class SwingDoor : MonoBehaviour
    {
        public string Connection;
        public string RoomA;
        public string RoomB;
        public BoxCollider Leaf;
        public float Angle { get; private set; }
        public bool NpcPassageRequested => _npcPassage;
        public bool Ready => _rooms != null && !_rooms.Busy
            && UnityEngine.SceneManagement.SceneManager.GetSceneByName(RoomA).isLoaded
            && UnityEngine.SceneManagement.SceneManager.GetSceneByName(RoomB).isLoaded;
        private Rigidbody _body;
        private XRGrabInteractable _grab;
        private RoomLoader _rooms;
        private IXRSelectInteractor _hand;
        private Quaternion _closed;
        private Vector3 _lastDirection;
        private float _target;
        private bool _npcPassage;
        private float _beforeNpc;
        private bool _legacyNpcPassage;
        private readonly HashSet<Object> _npcOwners = new HashSet<Object>();
        public void SetNpcPassage(bool open) { _legacyNpcPassage = open; RefreshNpcPassage(); }
        public void SetNpcPassage(Object owner, bool open)
        {
            if (ReferenceEquals(owner, null)) throw new System.ArgumentNullException(nameof(owner));
            if (open && owner != null) _npcOwners.Add(owner); else _npcOwners.Remove(owner);
            RefreshNpcPassage();
        }
        private void RefreshNpcPassage()
        {
            _npcOwners.RemoveWhere(owner => owner == null);
            bool open = _legacyNpcPassage || _npcOwners.Count > 0;
            if (open == _npcPassage) return;
            if (open) _beforeNpc = _target;
            _npcPassage = open;
            if (_hand == null) _target = open ? 100 : _beforeNpc;
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _grab = GetComponent<XRGrabInteractable>();
            _closed = transform.localRotation;
            _grab.selectEntered.AddListener(BeginGrab);
            _grab.selectExited.AddListener(EndGrab);
            // Activate/trigger while holding offers a one-handed accessible open/close.
            _grab.activated.AddListener(Activate);
        }

        private void BeginGrab(SelectEnterEventArgs args)
        {
            _hand = args.interactorObject;
            _lastDirection = Direction();
            _target = Angle;
        }

        private void EndGrab(SelectExitEventArgs args) { _hand = null; _target = Angle; }
        private void Activate(ActivateEventArgs args) => Toggle();

        private Vector3 Direction() => _hand == null ? Vector3.zero
            : Vector3.ProjectOnPlane(_hand.GetAttachTransform(_grab).position - transform.position, transform.up).normalized;

        public bool Toggle()
        {
            if (!Ready || !isActiveAndEnabled) return false;
            _target = Mathf.Abs(Angle) < 35 ? -100 : 0;
            return true;
        }

        private void Update()
        {
            RefreshNpcPassage();
            if (_rooms == null) _rooms = FindAnyObjectByType<RoomLoader>();
            // A closed solid leaf gates an incomplete preload, never a void beyond an open door.
            if (_grab.enabled != Ready) _grab.enabled = Ready;
            if (_npcPassage && _hand == null && Ready) _target = 100;
            if (_hand == null || !Ready) return;
            var direction = Direction();
            if (direction.sqrMagnitude < .5f || _lastDirection.sqrMagnitude < .5f)
            { _lastDirection = direction; return; }
            float delta = Vector3.SignedAngle(_lastDirection, direction, transform.up);
            _lastDirection = direction;
            _target = Mathf.Clamp(_target + delta, -105, 105);
        }

        private void FixedUpdate()
        {
            if (!Ready) return;
            var next = Mathf.MoveTowards(Angle, _target, 160 * Time.fixedDeltaTime);
            // Small angular steps prevent a held/activated door sweeping through the player.
            while (Mathf.Abs(next - Angle) > .01f)
            {
                float step = Mathf.MoveTowards(Angle, next, 1);
                var rotation = (transform.parent != null ? transform.parent.rotation : Quaternion.identity)
                    * _closed * Quaternion.Euler(0, step, 0);
                var center = transform.position + rotation * Leaf.transform.localPosition;
                var overlaps = Physics.OverlapBox(center, Vector3.Scale(Leaf.size, Leaf.transform.lossyScale) * .5f + Vector3.one * .025f,
                    rotation, ~0, QueryTriggerInteraction.Ignore);
                bool playerInWay = false;
                foreach (var hit in overlaps) if (hit is CharacterController) { playerInWay = true; break; }
                if (playerInWay) { _target = Angle; break; }
                Angle = step;
            }
            _body.MoveRotation((transform.parent != null ? transform.parent.rotation : Quaternion.identity)
                * _closed * Quaternion.Euler(0, Angle, 0));
            bool open = Mathf.Abs(Angle) > 8f;
            if (open != _wasOpen) { _wasOpen = open; ProcSense.VR.Audio.SoundPlayer.Instance?.Play(open ? "eq_door_open" : "eq_door_close"); }
        }
        private bool _wasOpen;

        // ------------------------------------------------------------- Quest test 23 Nov: a white closed door stood in the doorway behind the opened one

        /// <summary>The parts of a dressed doorway that belong to the leaf (as ContinuousHospitalSetup moves them onto the hinge).</summary>
        public static bool LeafPart(string name) => name == "Door leaf" || name == "Kick plate" || name.StartsWith("Observation ") || name == "Frosted observation inset"
            || name.StartsWith("Handle ") || name == "Pull handle" || name == "Door identity plate" || name == "Access notice" || name == "Hinge";

        /// <summary>
        /// Each doorway is dressed once in each of the two rooms it joins; the grabbable door uses one copy and the other copy's leaf must not stay standing in the opening. Hides the leaf parts
        /// of every other dressed doorway within <see cref="TwinRadius"/> of this one that has no working door of its own. Returns how many parts it hid.
        /// </summary>
        public int HideStaticTwins()
        {
            var mine = transform.parent;
            if (mine == null) return 0;
            int hidden = 0;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t == mine || !t.name.EndsWith(" architecture") || (t.position - mine.position).sqrMagnitude > TwinRadius * TwinRadius) continue;
                if (t.GetComponentInChildren<SwingDoor>() != null) continue;                        // a twin that is itself a working door keeps its leaf
                foreach (Transform part in t)
                    if (LeafPart(part.name) && part.gameObject.activeSelf) { part.gameObject.SetActive(false); hidden++; }
            }
            return hidden;
        }

        public const float TwinRadius = .4f;

        private void OnEnable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnRoomLoaded; HideStaticTwins(); }
        private void OnRoomLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => HideStaticTwins();

        private void OnDisable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnRoomLoaded; _hand = null; _npcOwners.Clear(); _legacyNpcPassage = _npcPassage = false; _target = Angle; }
        private void OnDestroy()
        {
            if (_grab == null) return;
            _grab.selectEntered.RemoveListener(BeginGrab);
            _grab.selectExited.RemoveListener(EndGrab);
            _grab.activated.RemoveListener(Activate);
        }
    }
}
