using UnityEngine;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// The trainee's own right arm during a performance: scrub sleeve, bare forearm and a blue examination glove, from a shoulder under the eyes to the hand. The hand follows what it holds (a syringe,
    /// torch, pen, mask), or is itself driven (pressing the abdomen, resting on the chest); a two-bone solve bends the elbow down and out, so the arm reaches instead of the object floating. Visual only.
    /// </summary>
    public sealed class TraineeArm : MonoBehaviour
    {
        public static TraineeArm Current { get; private set; }

        private const float Upper = .30f, Fore = .28f;
        private static readonly Color Glove = new Color(.33f, .52f, .86f), Skin = new Color(.80f, .62f, .50f), Scrubs = new Color(.16f, .36f, .45f);

        private Transform _head, _upper, _fore, _hand, _followed;
        private Transform[] _fingers;
        private bool _asHand;
        private float _grip, _shown;

        /// <summary>The hand's own transform (palm centre; forward = fingers, down = palm).</summary>
        public Transform Hand => _hand;

        /// <summary>The hand has reached what it follows and is holding it.</summary>
        public bool Holding { get; private set; }

        /// <summary>Reach for an object and take hold of it (waits until the hand is on it, at most 1.5 s).</summary>
        public System.Collections.IEnumerator Take(Transform target, bool asHand = false)
        {
            Follow(target, asHand);
            for (float s = 0; s < 1.5f && !Holding; s += Time.deltaTime) yield return null;
        }

        public static TraineeArm For(Transform head)
        {
            if (Current == null) Current = Build();
            Current._head = head;
            Current._shown = 0f;
            Current.gameObject.SetActive(true);
            Current.Follow(null);
            Current._hand.position = ActionPerformer.HandPoint(head) - Vector3.up * .15f;
            return Current;
        }

        /// <summary>Hold this object (the hand closes on it and follows it); with <paramref name="asHand"/> the hand itself is placed and turned like the target (pressing, resting). Null: the hand opens and lowers.</summary>
        public void Follow(Transform target, bool asHand = false) { _followed = target; _asHand = asHand; }

        public void Hide() { _followed = null; gameObject.SetActive(false); }

        private static TraineeArm Build()
        {
            var root = new GameObject("Trainee arm");
            var arm = root.AddComponent<TraineeArm>();
            arm._upper = Limb(root.transform, "Upper arm (sleeve)", .085f, Scrubs);
            arm._fore = Limb(root.transform, "Forearm", .062f, Skin);
            arm._upper.GetComponent<Renderer>().enabled = false;                                                             // the upper arm would sit at the edge of sight, huge and without a body: only the forearm is drawn
            PropLibrary.Shape(PrimitiveType.Cylinder, arm._fore, new Vector3(0, -.9f, 0), new Vector3(1.12f, .1f, 1.12f), Scrubs);   // the rolled-up scrub sleeve at the elbow
            PropLibrary.Shape(PrimitiveType.Cylinder, arm._fore, new Vector3(0, .8f, 0), new Vector3(1.15f, .2f, 1.15f), Glove);   // the glove's cuff over the wrist
            arm._hand = new GameObject("Gloved hand").transform; arm._hand.SetParent(root.transform, false);
            PropLibrary.Shape(PrimitiveType.Sphere, arm._hand, new Vector3(0, 0, 0), new Vector3(.082f, .03f, .1f), Glove);              // palm
            float[] x = { -.027f, -.009f, .009f, .027f }, len = { .045f, .052f, .049f, .038f };
            arm._fingers = new Transform[8];
            for (int i = 0; i < 4; i++)
            {
                var knuckle = new GameObject("Finger " + i).transform; knuckle.SetParent(arm._hand, false); knuckle.localPosition = new Vector3(x[i], -.002f, .045f);
                Segment(knuckle, len[i] * .55f, .0165f);
                var mid = new GameObject("Mid").transform; mid.SetParent(knuckle, false); mid.localPosition = new Vector3(0, 0, len[i] * .55f);
                Segment(mid, len[i] * .5f, .015f);
                arm._fingers[i * 2] = knuckle; arm._fingers[i * 2 + 1] = mid;
            }
            var thumb = new GameObject("Thumb").transform; thumb.SetParent(arm._hand, false); thumb.localPosition = new Vector3(-.038f, -.008f, .005f); thumb.localRotation = Quaternion.Euler(0, -45, 0);
            Segment(thumb, .045f, .019f);
            return arm;
        }

        private static Transform Limb(Transform parent, string name, float width, Color c)
        {
            var t = PropLibrary.Shape(PrimitiveType.Capsule, parent, Vector3.zero, new Vector3(width, .5f, width), c).transform;   // a capsule 1 unit tall: scaled along y to the bone's length each frame
            t.name = name;
            return t;
        }

        private static void Segment(Transform parent, float length, float width)
        {
            var s = PropLibrary.Shape(PrimitiveType.Capsule, parent, new Vector3(0, 0, length / 2f), new Vector3(width, length / 2f + width / 2f, width), Glove).transform;
            s.localRotation = Quaternion.Euler(90, 0, 0);
        }

        private void LateUpdate()
        {
            if (_head == null) return;
            _shown = Mathf.MoveTowards(_shown, 1f, Time.deltaTime * 3f);
            var flatFwd = _head.forward; flatFwd.y = 0; flatFwd = flatFwd.sqrMagnitude < 1e-6f ? Vector3.forward : flatFwd.normalized;
            var right = Vector3.Cross(Vector3.up, flatFwd);
            var shoulder = _head.position - Vector3.up * .27f + right * .19f - flatFwd * .05f;

            // where the hand goes and how it is turned
            Vector3 handPos; Quaternion handRot;
            if (_followed != null && _asHand) { handPos = _followed.position; handRot = _followed.rotation; _grip = Mathf.MoveTowards(_grip, .15f, Time.deltaTime * 3f); }
            else if (_followed != null)
            {
                var reach = _followed.position - shoulder; reach = reach.sqrMagnitude < 1e-6f ? flatFwd : reach.normalized;
                handPos = _followed.position - reach * .055f - Vector3.up * .012f;     // the object sits in the fingers, just ahead of the palm
                handRot = Quaternion.LookRotation(reach, Vector3.Cross(reach, right).sqrMagnitude < 1e-6f ? Vector3.up : Vector3.Cross(reach, right).normalized * -1f) * Quaternion.Euler(0, 0, -60f);   // the palm turned in toward the body, thumb up: a holding hand
                _grip = Mathf.MoveTowards(_grip, 1f, Time.deltaTime * 4f);
            }
            else
            {
                handPos = Vector3.Lerp(_hand.position, ActionPerformer.HandPoint(_head) - Vector3.up * .1f, Time.deltaTime * 4f);
                handRot = Quaternion.Slerp(_hand.rotation, Quaternion.LookRotation(flatFwd, Vector3.up), Time.deltaTime * 4f);
                _grip = Mathf.MoveTowards(_grip, 0f, Time.deltaTime * 3f);
            }
            if (_followed != null)
            {   // the hand travels to what it is about to hold (a reach), then stays with it
                float far = Vector3.Distance(_hand.position, handPos);
                _hand.SetPositionAndRotation(Vector3.MoveTowards(_hand.position, handPos, Time.deltaTime * (far > .05f ? 1.4f : 4f)), Quaternion.Slerp(_hand.rotation, handRot, Time.deltaTime * (far > .05f ? 6f : 20f)));
                if (far > .03f) _grip = Mathf.Min(_grip, .2f);                       // open until it arrives
                Holding = far <= .03f;
            }
            else { _hand.SetPositionAndRotation(handPos, handRot); Holding = false; }
            for (int i = 0; i < _fingers.Length; i++) _fingers[i].localRotation = Quaternion.Euler(Mathf.Lerp(8f, i % 2 == 0 ? 55f : 70f, _grip), 0, 0);

            // two-bone solve: the wrist sits behind the palm; the elbow bends down and out
            var wrist = handPos - (handRot * Vector3.forward) * .05f;
            var lean = wrist - shoulder; float most = Upper + Fore - .03f;
            if (lean.magnitude > most) shoulder += lean.normalized * (lean.magnitude - most);           // out of reach: the trainee leans in toward the patient
            var toWrist = wrist - shoulder; float d = Mathf.Clamp(toWrist.magnitude, .05f, Upper + Fore - .001f);
            var dir = toWrist.normalized;
            float a = Mathf.Acos(Mathf.Clamp((Upper * Upper + d * d - Fore * Fore) / (2f * Upper * d), -1f, 1f));
            var pole = (-Vector3.up + right * .6f).normalized; pole = (pole - Vector3.Dot(pole, dir) * dir).normalized;
            var elbow = shoulder + (dir * Mathf.Cos(a) + pole * Mathf.Sin(a)) * Upper;
            Place(_upper, shoulder, elbow);
            Place(_fore, elbow, wrist);
        }

        private static void Place(Transform limb, Vector3 a, Vector3 b)
        {
            var v = b - a; float len = Mathf.Max(.01f, v.magnitude);
            limb.position = (a + b) / 2f;
            limb.rotation = Quaternion.FromToRotation(Vector3.up, v / len);
            var s = limb.localScale; limb.localScale = new Vector3(s.x, len / 2f, s.z);
        }
    }
}
