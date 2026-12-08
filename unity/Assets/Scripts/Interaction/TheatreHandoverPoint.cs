using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ProcSense.VR.Interaction
{
    /// <summary>
    /// P3-INT-08: the handover point at the theatre entrance. Selecting it asks to hand the patient over (the game flow arms the submission); selecting it again within <see cref="ConfirmSeconds"/> sends it.
    /// It only calls the same flow the tablet button uses, so the engine still decides everything.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public sealed class TheatreHandoverPoint : MonoBehaviour
    {
        public const float ConfirmSeconds = 8f;
        public const string Ask = "Hand the patient over to theatre?\nSelect again to confirm";
        public const string Idle = "Theatre handover\nSelect to hand the patient over";
        [SerializeField] private TMP_Text label;
        private float armedAt = float.NegativeInfinity;

        public void Configure(TMP_Text text) { label = text; Show(Idle); }
        public bool Armed => Time.time - armedAt <= ConfirmSeconds;

        private void OnEnable() { GetComponent<XRSimpleInteractable>().selectEntered.AddListener(OnSelect); Show(Idle); Dress(); }

        // ---- the dressing that makes the point findable from across the room (P3-INT-08: "submission has a visible handover") ----
        public const string SignText = "THEATRE HANDOVER";
        public static readonly Color Waiting = new Color(.20f, .55f, 1f), Done = new Color(.20f, .80f, .35f), Neutral = new Color(.45f, .48f, .52f);
        public Renderer Ring { get; private set; }
        public TMP_Text Sign { get; private set; }
        public bool HandedOver { get; private set; }
        private MaterialPropertyBlock _block;

        /// <summary>Adds a sign above the desk and a floor ring around it (once). The ring borrows the desk's material, so no shader has to be found at run time.</summary>
        public void Dress()
        {
            if (Ring != null) return;
            var desk = transform.Find("Handover desk");
            var deskRenderer = desk != null ? desk.GetComponent<Renderer>() : GetComponentInChildren<Renderer>();
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Handover floor ring";
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0, .005f, 0);
            ring.transform.localScale = new Vector3(1.4f, .005f, 1.4f);
            var col = ring.GetComponent<Collider>(); col.enabled = false; if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            Ring = ring.GetComponent<Renderer>();
            Ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (deskRenderer != null) Ring.sharedMaterial = deskRenderer.sharedMaterial;
            var signGo = new GameObject("Handover sign", typeof(TextMeshPro));
            signGo.transform.SetParent(transform, false);
            signGo.transform.localPosition = new Vector3(0, 2.05f, 0);
            Sign = signGo.GetComponent<TextMeshPro>();
            Sign.text = SignText;
            Sign.fontSize = 1.6f;   // about 25 cm capitals: readable across the theatre, and inside the view from the door (capture of 7 Dec 2026)
            Sign.fontStyle = FontStyles.Bold;
            Sign.alignment = TextAlignmentOptions.Center;
            Sign.rectTransform.sizeDelta = new Vector2(3f, .6f);
            Paint(Neutral);
        }

        private void Paint(Color c)
        {
            if (Ring == null) return;
            _block ??= new MaterialPropertyBlock();
            Ring.GetPropertyBlock(_block);
            _block.SetColor("_BaseColor", c); _block.SetColor("_Color", c);
            Ring.SetPropertyBlock(_block);
            if (Sign != null) Sign.color = Color.Lerp(c, Color.white, .35f);
        }

        /// <summary>Ring colour for the moment: green once handed over, a slow blue pulse while a patient can be handed over, grey otherwise.</summary>
        public static Color RingColour(bool handedOver, bool playing, float time) =>
            handedOver ? Done : playing ? Color.Lerp(Waiting * .55f, Waiting, .5f + .5f * Mathf.Sin(time * 3f)) : Neutral;
        private void OnDisable() { GetComponent<XRSimpleInteractable>().selectEntered.RemoveListener(OnSelect); }

        private void OnSelect(UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs _) => Press(ContextPanel.FlowSource?.Invoke());

        /// <summary>One press. Public for tests, which pass their own flow.</summary>
        public void Press(ProcSense.VR.Flow.MenuFlow flow)
        {
            if (flow == null || flow.Phase != ProcSense.VR.Flow.MenuPhase.Playing) { Show("No patient to hand over"); return; }
            if (!Armed) { armedAt = Time.time; if (!flow.SubmitArmed) flow.Submit(); Show(Ask); return; }
            armedAt = float.NegativeInfinity;
            var outcome = flow.Submit();
            HandedOver = outcome != null && outcome.Accepted;
            Show(HandedOver ? "Patient handed over" : (flow.Message ?? Idle));
            if (HandedOver) Paint(Done);
        }

        private void Update()
        {
            if (armedAt > float.NegativeInfinity && !Armed) { armedAt = float.NegativeInfinity; Show(Idle); }
            var cam = Camera.main;
            if (label != null && cam != null) { var d = label.transform.position - cam.transform.position; d.y = 0; if (d.sqrMagnitude > .01f) label.transform.rotation = Quaternion.LookRotation(d); }   // the words face whoever walks up
            if (Sign != null && cam != null) { var d = Sign.transform.position - cam.transform.position; d.y = 0; if (d.sqrMagnitude > .01f) Sign.transform.rotation = Quaternion.LookRotation(d); }
            var flow = ContextPanel.FlowSource?.Invoke();
            if (flow != null && flow.Phase != ProcSense.VR.Flow.MenuPhase.Playing && flow.Phase != ProcSense.VR.Flow.MenuPhase.Results) HandedOver = false;   // a new case starts clean
            Paint(RingColour(HandedOver, flow != null && flow.Phase == ProcSense.VR.Flow.MenuPhase.Playing, Time.time));
        }
        private void Show(string text) { if (label != null) label.text = text; }
    }
}
