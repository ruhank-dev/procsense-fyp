using UnityEngine;

namespace ProcSense.VR.Views
{
    /// <summary>
    /// DT-331: the lying patient's arms rest on the mattress instead of being held in the air. Each upper arm is lowered until the elbow is just above the mattress, then the forearm until the wrist is,
    /// after the Animator each frame (or once, without one). Uses the mattress surface measured by <see cref="PatientProfiles.Settle"/>; it does nothing over no mattress. Presentation only.
    /// </summary>
    public sealed class RestingArms : MonoBehaviour
    {
        public const float Above = .035f, MaxDegrees = 50f;

        private Transform[] _upper = new Transform[2], _fore = new Transform[2], _hand = new Transform[2];
        private Animator _animator;
        private bool _done;

        private void Awake()
        {
            foreach (var t in GetComponentsInChildren<Transform>())
                for (int i = 0; i < 2; i++)
                {
                    string side = i == 0 ? "L" : "R";
                    if (t.name == "Bip01 " + side + " UpperArm") _upper[i] = t;
                    else if (t.name == "Bip01 " + side + " Forearm") _fore[i] = t;
                    else if (t.name == "Bip01 " + side + " Hand") _hand[i] = t;
                }
            _animator = GetComponentInChildren<Animator>();
        }

        private void LateUpdate()
        {
            bool animated = _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null;
            if (_done && !animated) return;
            for (int i = 0; i < 2; i++)
            {
                if (_upper[i] == null || _fore[i] == null || _hand[i] == null) continue;
                Lower(_upper[i], _fore[i].position);
                Lower(_fore[i], _hand[i].position);
            }
            _done = true;
        }

        /// <summary>Turns a bone downward about its joint so the point it carries (the next joint) comes to rest just above the mattress under it.</summary>
        public static void Lower(Transform joint, Vector3 end)
        {
            var top = PatientProfiles.TopAt(end);
            if (!top.HasValue) return;
            float drop = end.y - (top.Value + Above);
            var arm = end - joint.position; float len = arm.magnitude;
            if (drop <= .005f || len < .05f) return;
            var axis = Vector3.Cross(arm, Vector3.down);
            if (axis.sqrMagnitude < 1e-6f) return;
            float current = Mathf.Asin(Mathf.Clamp(arm.y / len, -1f, 1f));
            float wanted = Mathf.Asin(Mathf.Clamp((arm.y - drop) / len, -1f, 1f));
            float degrees = Mathf.Min(MaxDegrees, (current - wanted) * Mathf.Rad2Deg);
            joint.rotation = Quaternion.AngleAxis(degrees, axis.normalized) * joint.rotation;
        }
    }
}
