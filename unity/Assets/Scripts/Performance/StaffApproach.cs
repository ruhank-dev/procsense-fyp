using UnityEngine;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// A standing staff member spoken to turns their whole body toward the trainee and, when further than a conversation's distance, walks over (the Rocketbox walk loop, no root motion) and stops
    /// about 1.3 m away, then talks with gestures (the talking idle) while the scene is open. The walk is short (at most 2 m), never ends behind the trainee, and is skipped when the straight line
    /// passes over the bed. Seated people and the patient only turn their heads (<see cref="ProcSense.VR.Views.CharacterReactions"/>). Presentation only.
    /// </summary>
    public sealed class StaffApproach : MonoBehaviour
    {
        public const float Talk = 1.3f, MaxWalk = 2f, Speed = .9f, TurnDegreesPerSecond = 160f;

        private static RuntimeAnimatorController _walk, _talk;
        private Animator _animator;
        private RuntimeAnimatorController _idle;
        private bool _rootMotion, _active, _walking;
        private Transform _target;
        private Vector3 _goal;

        public bool Walking => _walking;

        public static StaffApproach Begin(Component person, Transform trainee)
        {
            if (person == null || trainee == null) return null;
            var animator = person.GetComponentInChildren<Animator>();
            if (animator == null) animator = person.GetComponentInParent<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null || animator.runtimeAnimatorController.name.Contains("Sitting")) return null;
            var body = animator.transform.IsChildOf(person.transform) ? person.transform : animator.transform;     // the whole person moves (the click target with the body under it)
            var a = body.GetComponent<StaffApproach>();
            if (a == null) a = body.gameObject.AddComponent<StaffApproach>();
            if (_walk == null) _walk = Resources.Load<RuntimeAnimatorController>("Animations/RB_Walk_Formal_Loop");
            if (_talk == null) _talk = Resources.Load<RuntimeAnimatorController>("Animations/RB_Idle_Talking_Loop");
            if (!a._active) { a._animator = animator; a._idle = animator.runtimeAnimatorController; a._rootMotion = animator.applyRootMotion; }
            a._active = true; a._target = trainee;
            a._goal = Goal(body.position, trainee.position);
            return a;
        }

        public static void End(Component person)
        {
            if (person == null) return;
            var a = person.GetComponent<StaffApproach>();
            if (a == null) a = person.GetComponentInParent<StaffApproach>();
            if (a == null || !a._active) return;
            a._active = false; a._walking = false;
            a.Use(a._idle); a._animator.applyRootMotion = a._rootMotion;
        }

        /// <summary>Where the person stops: on the line toward the trainee, a talking distance short of them, at most <see cref="MaxWalk"/> from where they stood, and not across the bed.</summary>
        public static Vector3 Goal(Vector3 from, Vector3 trainee)
        {
            var to = trainee - from; to.y = 0;
            float d = to.magnitude;
            if (d <= Talk + .1f) return from;
            var goal = from + to / d * Mathf.Min(MaxWalk, d - Talk);
            var bed = PatientCentre();
            if (bed.HasValue && DistanceToSegment(bed.Value, from, goal) < .75f) return from;    // the bed is in the way: they turn and talk from where they are
            return goal;
        }

        private static Vector3? PatientCentre()
        {
            foreach (var i in ProcSense.VR.Interaction.Interactable.All)
                if (i != null && i.EntityType == "patient" && i.isActiveAndEnabled && ActionPerformer.IsShown(i)) return i.transform.position;
            return null;
        }

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0;
            var ab = b - a; float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector3.Distance(p, a + ab * t);
        }

        private void Use(RuntimeAnimatorController c) { if (c != null && _animator != null && _animator.runtimeAnimatorController != c) _animator.runtimeAnimatorController = c; }

        private void Update()
        {
            if (!_active || _target == null || _animator == null) return;
            var pos = transform.position;
            var flat = _goal - pos; flat.y = 0;
            _walking = flat.magnitude > .05f;
            var look = _walking ? flat : (_target.position - pos);
            look.y = 0;
            if (look.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), TurnDegreesPerSecond * Time.deltaTime);
            if (_walking)
            {
                Use(_walk); _animator.applyRootMotion = false;
                if (Vector3.Angle(transform.forward, flat) < 35f) transform.position = Vector3.MoveTowards(pos, new Vector3(_goal.x, pos.y, _goal.z), Speed * Time.deltaTime);   // turn first, then step off
            }
            else Use(_talk ?? _idle);
        }
    }
}
