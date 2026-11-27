using System.Collections.Generic;
using UnityEngine;

namespace ProcSense.VR.Views
{
    /// <summary>
    /// Scenario play test of 27 November 2026: the standing staff (the bay doctor, the nurses, a visitor) held their arms out from the body with clenched fists and stood with the feet wide. The idle
    /// clips come from the UAL1 mannequin, whose proportions differ from the Rocketbox people, so retargeting splays the arms. After the Animator has posed the body this lowers the arms to the sides,
    /// brings them a little forward, lets the shoulders drop, opens the hands to a loose curl and narrows the stance. It works on the humanoid muscles as offsets and limits, so the idle's breathing
    /// and the talking gestures still play. Cosmetic only. It runs before every other LateUpdate that poses a body (the nurse's reach and steps in NurseVisitActor, <see cref="StaffArmGesture"/>),
    /// so their IK lands on top of the relaxed pose and is never undone by it.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class RelaxedStance : MonoBehaviour
    {
        /// <summary>Standing controllers that get the correction (the seated ones are left alone).</summary>
        public static readonly string[] Standing = { "RB_Idle_Loop", "RB_Idle_Talking_Loop" };

        public const float ArmDown = -.26f, ArmForward = .4f, ShoulderFrontMax = .45f, LegInOutMax = .1f, FingerOpen = .25f, ThumbOpen = .1f;

        private Animator _animator;
        private HumanPoseHandler _handler;
        private HumanPose _pose;
        private Transform _hips;
        private readonly List<int> _armDownUp = new List<int>(), _armFront = new List<int>(), _shoulderFront = new List<int>(), _legInOut = new List<int>(), _fingers = new List<int>(), _thumbs = new List<int>(), _spread = new List<int>();

        /// <summary>The adjusted value of one muscle (public for tests): arms lower and forward, shoulders not rolled back, legs not wide, fingers and thumbs no tighter than a loose curl.</summary>
        public static float Adjust(string muscle, float value)
        {
            if (muscle.EndsWith("Arm Down-Up")) return Mathf.Max(-1f, value + ArmDown);
            if (muscle.EndsWith("Arm Front-Back")) return Mathf.Min(1f, value + ArmForward);
            if (muscle.EndsWith("Shoulder Front-Back")) return Mathf.Min(value, ShoulderFrontMax);
            if (muscle.EndsWith("Upper Leg In-Out")) return Mathf.Min(value, LegInOutMax);
            if (IsFinger(muscle) && muscle.EndsWith("Stretched")) return Mathf.Max(value, muscle.Contains("Thumb") ? ThumbOpen : FingerOpen);
            if (IsFinger(muscle) && muscle.EndsWith("Spread")) return 0f;
            return value;
        }

        private static bool IsFinger(string n) => n.Contains("Thumb") || n.Contains("Index") || n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little");

        private void OnEnable()
        {
            _animator = GetComponent<Animator>();
            if (_animator == null || _animator.avatar == null || !_animator.avatar.isHuman) { enabled = false; return; }
            _handler = new HumanPoseHandler(_animator.avatar, _animator.transform);
            _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            _armDownUp.Clear(); _armFront.Clear(); _shoulderFront.Clear(); _legInOut.Clear(); _fingers.Clear(); _thumbs.Clear(); _spread.Clear();
            for (int i = 0; i < HumanTrait.MuscleCount; i++)
            {
                string n = HumanTrait.MuscleName[i];
                if (n.EndsWith("Arm Down-Up")) _armDownUp.Add(i);
                else if (n.EndsWith("Arm Front-Back")) _armFront.Add(i);
                else if (n.EndsWith("Shoulder Front-Back")) _shoulderFront.Add(i);
                else if (n.EndsWith("Upper Leg In-Out")) _legInOut.Add(i);
                else if (IsFinger(n) && n.EndsWith("Stretched")) (n.Contains("Thumb") ? _thumbs : _fingers).Add(i);
                else if (IsFinger(n) && n.EndsWith("Spread")) _spread.Add(i);
            }
        }

        private void OnDisable() { _handler?.Dispose(); _handler = null; }

        private void LateUpdate()
        {
            if (_handler == null || !_animator.isActiveAndEnabled || _hips == null) return;
            var hipsPos = _hips.localPosition; var hipsRot = _hips.localRotation;   // the pose round trip moves the hips on these rigs; the Animator's root stays as it was
            _handler.GetHumanPose(ref _pose);
            var m = _pose.muscles;
            foreach (int i in _armDownUp) m[i] = Mathf.Max(-1f, m[i] + ArmDown);
            foreach (int i in _armFront) m[i] = Mathf.Min(1f, m[i] + ArmForward);
            foreach (int i in _shoulderFront) m[i] = Mathf.Min(m[i], ShoulderFrontMax);
            foreach (int i in _legInOut) m[i] = Mathf.Min(m[i], LegInOutMax);
            foreach (int i in _fingers) m[i] = Mathf.Max(m[i], FingerOpen);
            foreach (int i in _thumbs) m[i] = Mathf.Max(m[i], ThumbOpen);
            foreach (int i in _spread) m[i] = 0f;
            _handler.SetHumanPose(ref _pose);
            _hips.localPosition = hipsPos; _hips.localRotation = hipsRot;
        }

        /// <summary>True for an Animator playing one of the <see cref="Standing"/> controllers.</summary>
        public static bool Wants(Animator a) => a != null && a.runtimeAnimatorController != null && System.Array.IndexOf(Standing, a.runtimeAnimatorController.name) >= 0;
    }

    /// <summary>Adds <see cref="RelaxedStance"/> to standing people as rooms load (checks every two seconds; rooms load additively after sign-in).</summary>
    public sealed class RelaxedStanceScanner : MonoBehaviour
    {
        private float _next;

        public static void Ensure()
        {
            if (FindAnyObjectByType<RelaxedStanceScanner>() == null) new GameObject("Relaxed stance").AddComponent<RelaxedStanceScanner>();
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2f;
            foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None))
                if (RelaxedStance.Wants(a) && a.GetComponent<RelaxedStance>() == null) a.gameObject.AddComponent<RelaxedStance>();
        }
    }
}
