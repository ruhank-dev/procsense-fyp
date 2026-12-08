using System.Collections;
using System.Collections.Generic;
using ProcSense.Core.Actions;
using ProcSense.VR.Bridge;
using ProcSense.VR.Interaction;
using UnityEngine;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// Turns an accepted action into what the trainee sees happen, in both menu and voice mode: the syringe goes to the arm and is pushed, the cannula is placed and stays, blood fills a tube that goes off to the
    /// laboratory, the thermometer goes to the ear, the mask goes on the face, the hand presses the abdomen, the form is signed, the phone goes to the ear, the notes are read; a conversation opens a cinematic
    /// scene with that character (<see cref="ConversationScene"/>), and a decision gets a cinematic card. The engine has already decided the action (<see cref="SimulationHost.Applied"/>): nothing here sends an
    /// action, changes the state or scores anything, and the props are visual-only copies. One performance plays at a time; a long queue drops the oldest.
    /// </summary>
    public sealed class ActionPerformer : MonoBehaviour
    {
        /// <summary>Off in the automated tests (they check the state, not the pictures); on in the app.</summary>
        public static bool Enabled = true;
        public static ActionPerformer Instance { get; private set; }

        public static System.Func<Transform> HeadSource = () => Camera.main != null ? Camera.main.transform : null;

        public PerformanceSpec Current { get; private set; }
        public int Performed { get; private set; }
        public readonly List<GameObject> Kept = new List<GameObject>();      // items left on the patient (cannula, mask)

        private readonly Queue<(SimAction action, PerformanceSpec spec)> _queue = new Queue<(SimAction, PerformanceSpec)>();
        private SimulationHost _host;
        private object _session;
        private bool _playing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("Action performer");
            DontDestroyOnLoad(go);
            go.AddComponent<ActionPerformer>();
            go.AddComponent<ConversationScene>();
        }

        private void Awake() { if (Instance != null && Instance != this) { Destroy(this); return; } Instance = this; }
        private void OnDestroy() { if (_host != null) _host.Applied -= OnApplied; if (Instance == this) Instance = null; }

        private void Update()
        {
            var host = SimulationHost.Instance;
            if (host != _host)
            {
                if (_host != null) _host.Applied -= OnApplied;
                _host = host;
                if (_host != null) _host.Applied += OnApplied;
            }
            var session = _host != null ? _host.Session : null;
            if (!ReferenceEquals(session, _session)) { _session = session; ClearKept(); _queue.Clear(); }
            if (!_playing && _queue.Count > 0) StartCoroutine(Play(_queue.Dequeue()));
        }

        public void OnApplied(SimAction action, ActionOutcome outcome)
        {
            if (!Enabled || action == null || outcome == null || !outcome.Accepted) return;
            var spec = PerformanceTable.For(action);
            if (spec == null) return;
            if (spec.Kind == PerformanceKind.Converse) { ConversationScene.Instance?.OnVerbal(action, spec); return; }
            while (_queue.Count >= 3) _queue.Dequeue();
            _queue.Enqueue((action, spec));
        }

        public void ClearKept()
        {
            foreach (var k in Kept) if (k != null) Destroy(k);
            Kept.Clear();
        }

        // ------------------------------------------------------------------ the performances

        private IEnumerator Play((SimAction action, PerformanceSpec spec) item)
        {
            _playing = true;
            Current = item.spec;
            Performed++;
            var head = HeadSource();
            if (head != null)
            {
                Caption caption = Caption.Show(item.spec.Title, head);
                IEnumerator body;
                switch (item.spec.Kind)
                {
                    case PerformanceKind.Inject: body = Needle(item.spec, head, false, false); break;
                    case PerformanceKind.Sample: body = item.spec.Target == BodyTarget.None ? Pot(head) : Needle(item.spec, head, true, false); break;
                    case PerformanceKind.Cannulate: body = Needle(item.spec, head, false, true); break;
                    case PerformanceKind.SendSample: body = SendTubes(head); break;
                    case PerformanceKind.Thermometer: case PerformanceKind.Glucose: body = Hold(item.spec, head, 1.8f, true); break;
                    case PerformanceKind.Oxygen: body = Mask(item.spec, head); break;
                    case PerformanceKind.Palpate: body = item.spec.Prop.Length > 0 ? Hold(item.spec, head, 2.2f, false) : Press(item.spec, head); break;
                    case PerformanceKind.CountBreaths: body = Breaths(head); break;
                    case PerformanceKind.Torch: body = Torch(head); break;
                    case PerformanceKind.Sign: body = Paper(item.spec, head, true); break;
                    case PerformanceKind.Tick: body = Paper(item.spec, head, false); break;
                    case PerformanceKind.Review: body = Tablet(head); break;
                    case PerformanceKind.Phone: body = Phone(head); break;
                    case PerformanceKind.Decision: body = Cinematic.DecisionCard(item.spec.Title, head); break;
                    default: body = null; break;
                }
                TraineeArm arm = null; GameObject tray = null;
                if (body != null && item.spec.Kind != PerformanceKind.Decision)
                {
                    arm = TraineeArm.For(head);

                }
                if (body != null) yield return body;
                if (arm != null) { arm.Follow(null); yield return new WaitForSeconds(.35f); arm.Hide(); }
                if (tray != null) Destroy(tray);
                caption?.Hide();
            }
            Current = null;
            _playing = false;
        }

        /// <summary>Where the trainee's working hand starts: low and to the right of the eyes.</summary>
        public static Vector3 HandPoint(Transform head) => head.position + Vector3.Cross(Vector3.up, Flat(head.forward)) * .24f - Vector3.up * .6f + Flat(head.forward) * .3f;      // the trolley at the trainee's right hip, just below sight

        /// <summary>The trainee's hand reaches for this and takes hold of it (or, as a hand, is placed like it); nothing when no arm is shown.</summary>
        private static IEnumerator Take(Transform t, bool asHand = false) => TraineeArm.Current != null && TraineeArm.Current.isActiveAndEnabled ? TraineeArm.Current.Take(t, asHand) : null;
        private static void Let(Transform t = null) { if (TraineeArm.Current != null) TraineeArm.Current.Follow(t); }
        private static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

        /// <summary>The patient the trainee sees. The bay holds several patient bodies (one per profile, and a hidden stand-in that only takes clicks); props go on the one being drawn.</summary>
        private static Transform PatientRoot()
        {
            Transform any = null;
            foreach (var i in Interactable.All)
            {
                if (i == null || i.EntityType != "patient" || !i.isActiveAndEnabled) continue;
                if (IsShown(i)) return i.transform;
                if (any == null) any = i.transform;
            }
            return any;
        }

        /// <summary>The character has a body drawn now (some renderer under it is on).</summary>
        public static bool IsShown(Interactable i)
        {
            foreach (var r in i.GetComponentsInChildren<Renderer>()) if (r.enabled && !(r is ParticleSystemRenderer)) return true;
            return false;
        }

        /// <summary>The point on the patient's body an action is aimed at, and the bone it belongs to (null without a humanoid rig).</summary>
        public static (Vector3 point, Transform bone) Target(BodyTarget target, Transform head)
        {
            var root = PatientRoot();
            if (root == null) return (head.position + Flat(head.forward) * .7f - Vector3.up * .3f, null);
            Transform B(HumanBodyBones b) => Bone(root, b);
            Vector3 toward(Vector3 p, float d) => p + (head.position - p).normalized * d;
            var hips = B(HumanBodyBones.Hips); var chest = B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine); var h = B(HumanBodyBones.Head);
            Vector3 centre = root.position + Vector3.up * .8f;
            var (front, up) = BodyFrame(root, head.position);
            switch (target)
            {
                case BodyTarget.Forearm:
                {
                    var (lower, hand) = Nearer(B(HumanBodyBones.LeftLowerArm), B(HumanBodyBones.LeftHand), B(HumanBodyBones.RightLowerArm), B(HumanBodyBones.RightHand), head.position);
                    return lower != null && hand != null ? (toward(Vector3.Lerp(lower.position, hand.position, .45f), .03f), lower) : (centre, root);
                }
                case BodyTarget.Finger:
                {
                    var (_, hand) = Nearer(B(HumanBodyBones.LeftLowerArm), B(HumanBodyBones.LeftHand), B(HumanBodyBones.RightLowerArm), B(HumanBodyBones.RightHand), head.position);
                    return hand != null ? (OnSurface(root, hand.position, Vector3.up, .03f, .05f), hand) : (centre, root);   // the back of the hand, on the skin
                }
                case BodyTarget.Ear: return h != null ? (h.position + (head.position - h.position).normalized * .09f, h) : (centre + Vector3.up * .3f, root);
                case BodyTarget.Face:
                {
                    var le = B(HumanBodyBones.LeftEye); var re = B(HumanBodyBones.RightEye);
                    if (le != null && re != null) return ((le.position + re.position) * .5f - up * .045f + front * .03f, h ?? le);   // over the nose and mouth: just below the eyes, in front of the face
                    var neck = B(HumanBodyBones.Neck);
                    if (h != null && neck != null)
                    {
                        var headAxis = (h.position - neck.position).normalized;                                  // the pillow tilts the head: the face looks partly toward the feet
                        var faceFront = (front - Vector3.Dot(front, headAxis) * headAxis).normalized;
                        var nose = FarthestSkin(root, h.position + headAxis * .07f, .13f, front);               // the nose tip: the skin near the head that stands out most in front of the body
                        if (nose.HasValue) return (nose.Value - headAxis * .015f + front * .012f, h);            // the mask's centre: over nose and mouth, resting on them
                        return (OnSurface(root, h.position + headAxis * .06f, faceFront, .1f, .05f), h);
                    }
                    return h != null ? (OnSurface(root, h.position, front, .1f), h) : (centre + Vector3.up * .3f, root);
                }
                case BodyTarget.Chest: return chest != null ? (OnSurface(root, chest.position, front, .12f), chest) : (centre, root);                               // on the front of the chest
                case BodyTarget.Abdomen: return hips != null && chest != null ? (OnSurface(root, Vector3.Lerp(hips.position, chest.position, .4f), front, .13f), hips) : (centre, root);
                default: return (centre, root);
            }
        }

        /// <summary>The point on the skin in front of a bone: the body's mesh is measured along the front direction near the bone (within 12 cm), so props rest on the gown or face instead of
        /// inside the body. Without a mesh, the bone plus the given depth.</summary>
        /// <summary>The point of the patient's drawn skin within <paramref name="radius"/> of <paramref name="near"/> that lies farthest along <paramref name="dir"/>, or null without a mesh.</summary>
        public static Vector3? FarthestSkin(Transform root, Vector3 near, float radius, Vector3 dir)
        {
            Vector3? best = null; float bestD = float.NegativeInfinity;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (smr.sharedMesh == null || !smr.enabled) continue;
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                foreach (var v in baked.vertices)
                {
                    var w = m.MultiplyPoint3x4(v);
                    if ((w - near).sqrMagnitude > radius * radius) continue;
                    float d = Vector3.Dot(w, dir);
                    if (d > bestD) { bestD = d; best = w; }
                }
                Destroy(baked);
            }
            return best;
        }

        /// <summary>The depth the last <see cref="OnSurface"/> measured (-1: no skin found), for the visual check.</summary>
        public static float LastSurfaceDepth;

        public static Vector3 OnSurface(Transform root, Vector3 bone, Vector3 front, float fallbackDepth, float radius = .12f)
        {
            float best = float.NegativeInfinity;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (smr.sharedMesh == null || !smr.enabled) continue;
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);   // BakeMesh(useScale: true) already applied the renderer's scale
                foreach (var v in baked.vertices)
                {
                    var w = m.MultiplyPoint3x4(v);
                    var d = w - bone;
                    if ((d - Vector3.Dot(d, front) * front).sqrMagnitude > radius * radius) continue;   // only the skin right in front of this bone
                    best = Mathf.Max(best, Vector3.Dot(d, front));
                }
                Destroy(baked);
            }
            LastSurfaceDepth = float.IsNegativeInfinity(best) ? -1f : best;
            return bone + front * (float.IsNegativeInfinity(best) || best < .02f ? fallbackDepth : best + .01f);
        }

        private static readonly Dictionary<HumanBodyBones, string> RocketboxNames = new Dictionary<HumanBodyBones, string>
        {
            { HumanBodyBones.Hips, "Bip01 Pelvis" }, { HumanBodyBones.Spine, "Bip01 Spine" }, { HumanBodyBones.Chest, "Bip01 Spine2" }, { HumanBodyBones.Neck, "Bip01 Neck" }, { HumanBodyBones.Head, "Bip01 Head" },
            { HumanBodyBones.LeftUpperLeg, "Bip01 L Thigh" }, { HumanBodyBones.RightUpperLeg, "Bip01 R Thigh" },
            { HumanBodyBones.LeftLowerArm, "Bip01 L Forearm" }, { HumanBodyBones.RightLowerArm, "Bip01 R Forearm" }, { HumanBodyBones.LeftHand, "Bip01 L Hand" }, { HumanBodyBones.RightHand, "Bip01 R Hand" },
        };

        /// <summary>A bone of the patient's body: from a humanoid Animator when there is one, else by its Rocketbox name (the bay's patients carry a Bip01 rig without a humanoid avatar).</summary>
        public static Transform Bone(Transform root, HumanBodyBones b)
        {
            if (root == null) return null;
            var animator = root.GetComponentInChildren<Animator>();
            if (animator != null && animator.avatar != null && animator.avatar.isHuman) return animator.GetBoneTransform(b);
            if (!RocketboxNames.TryGetValue(b, out var name)) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>()) if (t.name == name) return t;
            return null;
        }

        /// <summary>The way the front of the patient's body faces (up when lying, forward when sitting) and the way the body runs from hips to head. Without a humanoid rig: toward the eye, and up.</summary>
        public static (Vector3 front, Vector3 up) BodyFrame(Transform root, Vector3 eye)
        {
            Transform B(HumanBodyBones b) => Bone(root, b);
            var hips = B(HumanBodyBones.Hips); var chest = B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine);
            var l = B(HumanBodyBones.LeftUpperLeg); var r = B(HumanBodyBones.RightUpperLeg);
            if (hips == null || chest == null || l == null || r == null)
            {
                var at = root != null ? root.position : eye;
                var toward = eye - at; return (toward.sqrMagnitude > 1e-6f ? toward.normalized : Vector3.up, Vector3.up);
            }
            var up = (chest.position - hips.position).normalized;
            var right = (r.position - l.position).normalized;
            var front = Vector3.Cross(right, up).normalized;           // a humanoid facing +z: right +x, up +y, front +z
            if (Vector3.Dot(front, Vector3.up) < -.3f) front = -front;  // a mirrored rig: the front never faces down into the mattress
            return (front, up);
        }

        private static (Transform lower, Transform hand) Nearer(Transform ll, Transform lh, Transform rl, Transform rh, Vector3 eye)
        {
            if (rl == null || rh == null) return (ll, lh);
            if (ll == null || lh == null) return (rl, rh);
            return (Vector3.Distance(lh.position, eye) <= Vector3.Distance(rh.position, eye)) ? (ll, lh) : (rl, rh);
        }

        private static IEnumerator Move(Transform t, Vector3 from, Vector3 to, float seconds, Quaternion? rotation = null)
        {
            var rot = rotation ?? ((to - from).sqrMagnitude > 1e-6f ? Quaternion.LookRotation(to - from) : t.rotation);
            for (float s = 0; s < seconds; s += Time.deltaTime)
            {
                if (t == null) yield break;
                float k = Mathf.SmoothStep(0, 1, s / seconds);
                t.position = Vector3.Lerp(from, to, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * Mathf.Min(.05f, (to - from).magnitude * .15f));   // a hand moves in a slight arc, not a straight line
                t.rotation = Quaternion.Slerp(t.rotation, rot, .2f);
                yield return null;
            }
            if (t != null) t.position = to;
        }

        private static void React(CharacterState state)
        {
            var root = PatientRoot();
            if (root != null) ProcSense.VR.Views.CharacterReactions.For(root)?.Trigger(state == CharacterState.Wince ? ProcSense.VR.Views.CharacterReactions.State.Refuse : ProcSense.VR.Views.CharacterReactions.State.Acknowledge, 1.2f);
        }
        private enum CharacterState { Wince, Nod }

        /// <summary>A syringe or cannula: from the hand to the arm, in, the plunger pushed (or the tube filling), out. A cannula leaves its hub taped on the arm.</summary>
        private IEnumerator Needle(PerformanceSpec spec, Transform head, bool fillTube, bool leaveCannula)
        {
            var (point, bone) = Target(spec.Target, head);
            var prop = PropLibrary.Make(spec.Prop, .12f, new Color(.92f, .95f, 1f), PrimitiveType.Cylinder, new Vector3(.015f, .06f, .015f)).transform;
            var start = HandPoint(head);
            var approach = point + (head.position - point).normalized * .09f + Vector3.up * .02f;
            prop.position = start; prop.rotation = Quaternion.LookRotation(Flat(head.forward));
            yield return Take(prop);
            yield return Move(prop, start, approach, .9f, Quaternion.LookRotation(point - approach));
            var swab = PropLibrary.Shape(PrimitiveType.Sphere, null, Vector3.zero, Vector3.one * .02f, Color.white).transform;    // the skin is cleaned first
            swab.position = point + Vector3.up * .01f;
            for (float s = 0; s < .6f; s += Time.deltaTime) { swab.position = point + Vector3.up * .01f + new Vector3(Mathf.Sin(s * 18f), 0, Mathf.Cos(s * 18f)) * .012f; yield return null; }
            Destroy(swab.gameObject);
            var inside = Vector3.Lerp(approach, point, .82f);
            yield return Move(prop, approach, inside, .35f, prop.rotation);
            React(CharacterState.Wince);
            Transform tube = null;
            if (fillTube)
            {
                tube = PropLibrary.Shape(PrimitiveType.Capsule, prop, new Vector3(0, .5f, -.4f), new Vector3(.25f, 0.01f, .25f), new Color(.55f, .04f, .06f)).transform;
            }
            float hold = fillTube ? 2.2f : 1.6f;
            var baseScale = prop.localScale;
            for (float s = 0; s < hold; s += Time.deltaTime)
            {
                float k = s / hold;
                if (tube != null) tube.localScale = new Vector3(.25f, Mathf.Lerp(.01f, .45f, k), .25f);                      // blood fills the tube
                else prop.localScale = new Vector3(baseScale.x, baseScale.y, baseScale.z * (1f - .12f * k));                // the plunger goes down
                yield return null;
            }
            if (leaveCannula && bone != null)
            {
                var hub = PropLibrary.Shape(PrimitiveType.Cube, bone, Vector3.zero, Vector3.one * .02f, new Color(1f, .85f, .2f)).transform;   // the cannula hub, with its yellow (20G-style) cap, stays on the arm
                hub.position = point; hub.SetParent(bone, true); hub.localScale = Vector3.one * .02f / Mathf.Max(1e-4f, bone.lossyScale.x);
                PropLibrary.Shape(PrimitiveType.Cube, hub, new Vector3(0, -.3f, 0), new Vector3(2.2f, .15f, 1.6f), new Color(.95f, .95f, .93f, .8f));
                hub.name = "Cannula in place";
                Kept.Add(hub.gameObject);
            }
            yield return Move(prop, prop.position, approach + Vector3.up * .08f, .4f, prop.rotation);
            if (tube != null)
            {
                tube.SetParent(null, true);
                var off = head.position - head.right * .5f - Vector3.up * .4f;          // to the sample tray on the trainee's left
                yield return Move(tube, tube.position, off, .8f, tube.rotation);
                Destroy(tube.gameObject, .3f);
            }
            yield return Move(prop, prop.position, start, .6f, prop.rotation);
            Destroy(prop.gameObject);
            React(CharacterState.Nod);
        }

        /// <summary>A thermometer at the ear or a meter at the finger: held there, its light blinks when the reading is ready.</summary>
        private IEnumerator Hold(PerformanceSpec spec, Transform head, float seconds, bool beep)
        {
            var (point, _) = Target(spec.Target, head);
            var prop = PropLibrary.Make(spec.Prop, spec.Kind == PerformanceKind.Glucose ? .1f : .14f, new Color(.95f, .95f, .97f)).transform;
            var start = HandPoint(head);
            prop.position = start;
            yield return Take(prop);
            yield return Move(prop, start, point, 1f, Quaternion.LookRotation(point - start));
            var light = PropLibrary.Shape(PrimitiveType.Sphere, null, Vector3.zero, Vector3.one * .012f, new Color(.2f, 1f, .4f)).transform;
            light.position = point + (head.position - point).normalized * .05f + Vector3.up * .03f;
            light.gameObject.SetActive(false);
            for (float s = 0; s < seconds; s += Time.deltaTime)
            {
                if (beep) light.gameObject.SetActive(s > seconds * .7f && Mathf.Repeat(s, .3f) < .15f);
                yield return null;
            }
            Destroy(light.gameObject);
            yield return Move(prop, prop.position, start, .7f, prop.rotation);
            Destroy(prop.gameObject);
        }

        /// <summary>The mask goes over the face and stays there, with its tubing to the wall.</summary>
        private IEnumerator Mask(PerformanceSpec spec, Transform head)
        {
            var (point, bone) = Target(spec.Target, head);
            var prop = PropLibrary.Make(spec.Prop, .14f, new Color(.85f, .95f, .9f, .85f), PrimitiveType.Sphere, new Vector3(.1f, .06f, .08f)).transform;
            foreach (var r in prop.GetComponentsInChildren<Renderer>()) PropLibrary.Tint(r.gameObject, new Color(.74f, .9f, .82f, 1f));   // the model's clear plastic hardly shows on the face: a pale green mask, as worn on the ward
            var start = HandPoint(head);
            prop.position = start;
            var (front, up) = BodyFrame(PatientRoot(), head.position);
            var rootT = PatientRoot(); var hb = Bone(rootT, HumanBodyBones.Head); var nb = Bone(rootT, HumanBodyBones.Neck);
            var hAxis = hb != null && nb != null ? (hb.position - nb.position).normalized : up;
            var fFront = (front - Vector3.Dot(front, hAxis) * hAxis).normalized;
            yield return Take(prop);
            yield return Move(prop, start, point + fFront * .04f, .9f, Quaternion.LookRotation(hAxis, fFront));
            yield return Move(prop, prop.position, point, .45f, Quaternion.LookRotation(hAxis, fFront));     // lowered onto the face, then the strap goes on
            yield return new WaitForSeconds(.35f);
            Let();   // the mask model lies flat (its cup opens along its own down axis): turned so it lies on the face, the top toward the forehead
            React(CharacterState.Nod);
            if (bone != null) { prop.SetParent(bone, true); prop.name = "Oxygen mask on"; Kept.Add(prop.gameObject); }
            else Destroy(prop.gameObject, 2f);
        }

        /// <summary>The hand presses the abdomen gently, quadrant by quadrant.</summary>
        private IEnumerator Press(PerformanceSpec spec, Transform head)
        {
            var (point, _) = Target(spec.Target, head);
            var hand = new GameObject("Examining hand target").transform;
            var facing = Quaternion.LookRotation(Flat(point - head.position), Vector3.up);          // palm down, fingers pointing away from the trainee across the body
            var start = HandPoint(head);
            hand.position = start; hand.rotation = facing;
            yield return Take(hand, true);
            yield return Move(hand, start, point + Vector3.up * .05f, .8f, facing);
            var across = Vector3.Cross(Vector3.up, (head.position - point).normalized).normalized;
            Vector3[] spots = { point - across * .06f, point + across * .06f, point + across * .06f + Vector3.up * .0f - (head.position - point).normalized * .05f, point - across * .06f - (head.position - point).normalized * .05f };
            foreach (var spot in spots)
            {
                yield return Move(hand, hand.position, spot + Vector3.up * .04f, .25f, facing);
                yield return Move(hand, hand.position, spot, .3f, facing);
                yield return Move(hand, hand.position, spot + Vector3.up * .04f, .25f, facing);
            }
            React(CharacterState.Wince);
            yield return Move(hand, hand.position, start, .6f, facing);
            Destroy(hand.gameObject);
        }

        /// <summary>A pulsing ring on the chest marks each breath while they are counted.</summary>
        private IEnumerator Breaths(Transform head)
        {
            var (point, _) = Target(BodyTarget.Chest, head);
            var ring = PropLibrary.Shape(PrimitiveType.Cylinder, null, Vector3.zero, new Vector3(.12f, .002f, .12f), new Color(.4f, .8f, 1f, .5f)).transform;
            ring.position = point;
            var hand = new GameObject("Hand on chest").transform;
            var facing = Quaternion.LookRotation(Flat(point - head.position), Vector3.up);
            hand.position = HandPoint(head); hand.rotation = facing;
            yield return Take(hand, true);
            yield return Move(hand, hand.position, point + Vector3.up * .025f, .8f, facing);
            for (float s = 0; s < 4f; s += Time.deltaTime) { float k = .5f + .5f * Mathf.Sin(s * Mathf.PI * 2f / 1.6f); ring.localScale = new Vector3(.1f + .05f * k, .002f, .1f + .05f * k); hand.position = point + Vector3.up * (.022f + .008f * k); yield return null; }   // the hand rises and falls with each breath
            Destroy(ring.gameObject);
            Let(); Destroy(hand.gameObject, 1f);
        }

        /// <summary>A pen torch lights the mouth.</summary>
        private IEnumerator Torch(Transform head)
        {
            var (point, _) = Target(BodyTarget.Face, head);
            var torch = PropLibrary.Shape(PrimitiveType.Cylinder, null, Vector3.zero, new Vector3(.015f, .06f, .015f), new Color(.2f, .2f, .22f)).transform;
            var start = HandPoint(head);
            torch.position = start;
            yield return Take(torch);
            var (faceFront, _) = BodyFrame(PatientRoot(), head.position);
            var aim = point + (faceFront + (head.position - point).normalized * .5f).normalized * .16f;   // in front of the face, a little toward the trainee
            yield return Move(torch, start, aim, .8f, Quaternion.LookRotation(point - aim) * Quaternion.Euler(90, 0, 0));
            var lightGo = new GameObject("Pen torch light"); var l = lightGo.AddComponent<Light>();
            l.type = LightType.Spot; l.range = .6f; l.spotAngle = 25f; l.intensity = 3f; l.color = new Color(1f, .97f, .9f);
            lightGo.transform.position = aim; lightGo.transform.rotation = Quaternion.LookRotation(point - aim);
            yield return new WaitForSeconds(1.6f);
            Destroy(lightGo);
            yield return Move(torch, torch.position, start, .6f, torch.rotation);
            Destroy(torch.gameObject);
        }

        /// <summary>A sample pot is filled and capped (urine and pregnancy tests).</summary>
        private IEnumerator Pot(Transform head)
        {
            var pot = PropLibrary.Shape(PrimitiveType.Cylinder, null, Vector3.zero, new Vector3(.05f, .04f, .05f), new Color(.9f, .9f, .9f, .6f)).transform;
            pot.position = HandPoint(head) + Flat(head.forward) * .15f;
            yield return Take(pot);
            var fill = PropLibrary.Shape(PrimitiveType.Cylinder, pot, new Vector3(0, -.9f, 0), new Vector3(.9f, .05f, .9f), new Color(.95f, .85f, .3f));
            for (float s = 0; s < 1.5f; s += Time.deltaTime) { fill.transform.localScale = new Vector3(.9f, Mathf.Lerp(.05f, .7f, s / 1.5f), .9f); fill.transform.localPosition = new Vector3(0, -1f + fill.transform.localScale.y, 0); yield return null; }
            var cap = PropLibrary.Shape(PrimitiveType.Cylinder, pot, new Vector3(0, 1.4f, 0), new Vector3(1.05f, .15f, 1.05f), new Color(.9f, .2f, .2f));
            yield return Move(cap.transform, cap.transform.position, pot.position + Vector3.up * .042f, .4f, pot.rotation);
            yield return new WaitForSeconds(.6f);
            Destroy(pot.gameObject);
        }

        /// <summary>The labelled tubes go into a bag and off towards the door.</summary>
        private IEnumerator SendTubes(Transform head)
        {
            var bag = PropLibrary.Shape(PrimitiveType.Cube, null, Vector3.zero, new Vector3(.12f, .18f, .02f), new Color(.8f, .9f, 1f, .6f)).transform;
            bag.position = HandPoint(head) + Flat(head.forward) * .1f;
            for (int i = 0; i < 3; i++) PropLibrary.Shape(PrimitiveType.Capsule, bag, new Vector3(-.3f + .3f * i, 0, 0), new Vector3(.18f, .35f, .5f), i == 0 ? new Color(.6f, .05f, .07f) : i == 1 ? new Color(.55f, .1f, .5f) : new Color(.9f, .7f, .1f));
            yield return Take(bag);
            yield return new WaitForSeconds(.5f);
            yield return Move(bag, bag.position, bag.position + Vector3.up * .15f - head.right * .25f, .6f, bag.rotation);
            Let();                                                                  // handed to the porter: it goes off toward the door on its own
            yield return Move(bag, bag.position, bag.position - Flat(head.forward) * 1.5f - head.right * .8f, 1.2f, bag.rotation);
            Destroy(bag.gameObject);
        }

        /// <summary>A form or chart in front of the trainee: a signature is written across it, or a tick is drawn.</summary>
        private IEnumerator Paper(PerformanceSpec spec, Transform head, bool signature)
        {
            var paper = PropLibrary.Make(spec.Prop, .3f, new Color(.97f, .97f, .94f), PrimitiveType.Cube, new Vector3(.21f, .297f, .004f)).transform;
            var at = head.position + Flat(head.forward) * .42f - Vector3.up * .22f;
            var face = Quaternion.LookRotation(at - head.position) * Quaternion.Euler(-30, 0, 0);
            paper.position = HandPoint(head); paper.rotation = face;
            yield return Take(paper);
            yield return Move(paper, paper.position, at, .6f, face);
            var pen = PropLibrary.Shape(PrimitiveType.Cylinder, null, Vector3.zero, new Vector3(.008f, .06f, .008f), new Color(.1f, .15f, .5f)).transform;
            pen.position = at - (face * Vector3.forward) * .05f; pen.rotation = face * Quaternion.Euler(30, 0, 0);
            yield return Take(pen);
            var line = new GameObject("Ink").AddComponent<LineRenderer>();
            line.widthMultiplier = .0025f; line.useWorldSpace = true; line.material = new Material(Shader.Find("Sprites/Default")); line.startColor = line.endColor = new Color(.05f, .1f, .45f);
            var right = face * Vector3.right; var up = face * Vector3.up; var outward = -(face * Vector3.forward) * .006f;
            var origin = at - up * .08f - right * .06f + outward;
            var points = new List<Vector3>();
            int steps = signature ? 60 : 24;
            for (int i = 0; i <= steps; i++)
            {
                float k = i / (float)steps;
                Vector3 p = signature ? origin + right * (k * .13f) + up * (Mathf.Sin(k * 22f) * .012f + Mathf.Sin(k * 7f) * .006f)
                                      : (k < .35f ? origin + right * (k / .35f * .02f) - up * (k / .35f * .02f) : origin + right * (.02f + (k - .35f) / .65f * .045f) - up * .02f + up * ((k - .35f) / .65f * .06f));
                points.Add(p);
                line.positionCount = points.Count; line.SetPositions(points.ToArray());
                pen.position = p + up * .03f; pen.rotation = face * Quaternion.Euler(30, 0, 0);
                yield return null; yield return null;
            }
            Let(paper);
            Destroy(pen.gameObject);
            yield return new WaitForSeconds(.5f);
            line.transform.SetParent(paper, true); line.useWorldSpace = false;
            var pts = new Vector3[line.positionCount]; for (int i = 0; i < pts.Length; i++) pts[i] = paper.InverseTransformPoint(points[i]); line.SetPositions(pts);
            yield return Move(paper, paper.position, paper.position - Vector3.up * .3f + head.right * .3f, .6f, face);
            Destroy(paper.gameObject);
        }

        /// <summary>The tablet is lifted and read: a highlight runs down the page.</summary>
        private IEnumerator Tablet(Transform head)
        {
            var tablet = PropLibrary.Shape(PrimitiveType.Cube, null, Vector3.zero, new Vector3(.24f, .17f, .01f), new Color(.08f, .09f, .11f)).transform;
            var at = head.position + Flat(head.forward) * .45f - Vector3.up * .2f;
            var face = Quaternion.LookRotation(at - head.position);
            tablet.position = HandPoint(head); tablet.rotation = face;
            yield return Take(tablet);
            yield return Move(tablet, tablet.position, at, .5f, face);
            var screen = PropLibrary.Shape(PrimitiveType.Cube, tablet, new Vector3(0, 0, -.6f), new Vector3(.92f, .9f, .1f), new Color(.85f, .92f, 1f));
            var bar = PropLibrary.Shape(PrimitiveType.Cube, tablet, new Vector3(0, .4f, -.8f), new Vector3(.9f, .08f, .1f), new Color(.3f, .6f, 1f)).transform;
            for (float s = 0; s < 1.3f; s += Time.deltaTime) { bar.localPosition = new Vector3(0, Mathf.Lerp(.4f, -.4f, s / 1.3f), -.8f); yield return null; }
            yield return Move(tablet, tablet.position, HandPoint(head), .5f, face);
            Destroy(tablet.gameObject);
        }

        /// <summary>The phone goes to the ear; rings show the call.</summary>
        private IEnumerator Phone(Transform head)
        {
            var phone = PropLibrary.Shape(PrimitiveType.Cube, null, Vector3.zero, new Vector3(.07f, .14f, .01f), new Color(.1f, .1f, .12f)).transform;
            var start = HandPoint(head);
            var ear = head.position + head.right * .09f - Vector3.up * .02f;
            phone.position = start;
            yield return Take(phone);
            yield return Move(phone, start, ear, .7f, Quaternion.LookRotation(head.right));
            for (int i = 0; i < 3; i++)
            {
                var ring = PropLibrary.Shape(PrimitiveType.Cylinder, null, Vector3.zero, new Vector3(.02f, .001f, .02f), new Color(.4f, .8f, 1f, .6f)).transform;
                ring.position = ear + head.right * .03f; ring.rotation = Quaternion.LookRotation(head.up, head.right);
                for (float s = 0; s < .45f; s += Time.deltaTime) { ring.localScale = new Vector3(.02f + s * .2f, .001f, .02f + s * .2f); yield return null; }
                Destroy(ring.gameObject);
            }
            yield return new WaitForSeconds(.6f);
            yield return Move(phone, phone.position, start, .6f, phone.rotation);
            Destroy(phone.gameObject);
        }
    }
}
