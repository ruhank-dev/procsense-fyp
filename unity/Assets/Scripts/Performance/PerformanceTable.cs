using System.Collections.Generic;
using ProcSense.Core.Actions;

namespace ProcSense.VR.Performance
{
    /// <summary>How an accepted action is shown: a physical procedure with equipment, paperwork, a call, a conversation with a character, or a decision.</summary>
    public enum PerformanceKind
    {
        None, Inject, Cannulate, Sample, SendSample, Thermometer, Glucose, Oxygen, Palpate, CountBreaths, Torch, Sign, Tick, Review, Phone, Converse, Decision
    }

    /// <summary>Where on the patient a physical action happens.</summary>
    public enum BodyTarget { None, Forearm, Ear, Finger, Face, Abdomen, Chest }

    public sealed class PerformanceSpec
    {
        public PerformanceKind Kind;
        public string Prop = "";            // a PropLibrary name ("" = a built shape)
        public BodyTarget Target;
        public string Role = "";            // who is talked to (Converse) or who reacts
        public string Title = "";           // the words on the decision card or the action caption
        public bool Persistent;             // the item stays on the patient (a cannula, an oxygen mask) until a new session

        public PerformanceSpec(PerformanceKind kind, string prop = "", BodyTarget target = BodyTarget.None, string role = "", string title = "", bool persistent = false)
        { Kind = kind; Prop = prop; Target = target; Role = role; Title = title; Persistent = persistent; }
    }

    /// <summary>
    /// Every verb of the action catalogue mapped to the way it is performed (presentation only: the engine has already accepted the action, nothing here decides anything clinical). Verbs another view already animates
    /// (the BP cuff, the sensors, the wristband nurse, transport, waiting) are left to that view. Pure, so it is tested without a scene.
    /// </summary>
    public static class PerformanceTable
    {
        private static readonly Dictionary<string, PerformanceSpec> Map = new Dictionary<string, PerformanceSpec>
        {
            // conversations with the patient
            { "introduce_self", Talk("patient") }, { "ask_identity", Talk("patient") }, { "read_name_to_patient", Talk("patient") }, { "confirm_identity", Talk("patient") },
            { "ask_allergies", Talk("patient") }, { "ask_allergy_reaction", Talk("patient") }, { "ask_reason_for_admission", Talk("patient") }, { "ask_responsible_adult", Talk("patient") },
            { "ask", Talk("patient") }, { "answer_question", Talk("patient") }, { "summarise", Talk("patient") }, { "ask_exam_permission", Talk("patient") }, { "ask_pain_score", Talk("patient") },
            { "assess_acvpu", Talk("patient") }, { "offer_chaperone", Talk("patient") }, { "check_capacity", Talk("patient") }, { "consent_discussion", Talk("patient") }, { "teach_back", Talk("patient") },
            // conversations with staff
            { "report_mismatch", Talk("nurse") }, { "request_wristband", Talk("nurse") }, { "tell_anaesthetist", Talk("anaesthetist") }, { "say_concern", Talk("anaesthetist") },
            { "escalate", Talk("doctor") }, { "complete_time_out", Talk("theatre_team") },
            // physical procedures on the patient
            { "request_medication", new PerformanceSpec(PerformanceKind.Inject, "syringe", BodyTarget.Forearm, "patient", "Giving the medicine") },
            { "request_fluids", new PerformanceSpec(PerformanceKind.Inject, "syringe", BodyTarget.Forearm, "patient", "Starting the fluids") },
            { "request_iv_access", new PerformanceSpec(PerformanceKind.Cannulate, "iv_cannula_kit", BodyTarget.Finger, "patient", "Inserting the cannula", true)   /* the back of the hand: a usual site, and skin the trainee can see */ },
            { "take_sample", new PerformanceSpec(PerformanceKind.Sample, "syringe", BodyTarget.Forearm, "patient", "Taking blood") },
            { "send_samples", new PerformanceSpec(PerformanceKind.SendSample, "", BodyTarget.None, "", "Samples sent to the laboratory") },
            { "measure_temperature", new PerformanceSpec(PerformanceKind.Thermometer, "tympanic_thermometer", BodyTarget.Ear, "patient", "Measuring the temperature") },
            { "perform_bedside_test", new PerformanceSpec(PerformanceKind.Glucose, "glucose_meter", BodyTarget.Finger, "patient", "Bedside test") },
            { "request_oxygen", new PerformanceSpec(PerformanceKind.Oxygen, "simple_mask", BodyTarget.Face, "patient", "Oxygen on", true) },
            { "examine", new PerformanceSpec(PerformanceKind.Palpate, "", BodyTarget.Abdomen, "patient", "Examining") },
            { "murphy_test", new PerformanceSpec(PerformanceKind.Palpate, "", BodyTarget.Abdomen, "patient", "Murphy's sign") },
            { "count_rr", new PerformanceSpec(PerformanceKind.CountBreaths, "", BodyTarget.Chest, "patient", "Counting breaths") },
            { "airway_check", new PerformanceSpec(PerformanceKind.Torch, "", BodyTarget.Face, "patient", "Checking the airway") },
            // paperwork
            { "sign_consent", new PerformanceSpec(PerformanceKind.Sign, "consent_form", BodyTarget.None, "patient", "Consent signed") },
            { "sign_ward_checklist", new PerformanceSpec(PerformanceKind.Sign, "clipboard_chart", BodyTarget.None, "nurse", "Ward checklist signed") },
            { "document_treatment", new PerformanceSpec(PerformanceKind.Sign, "clipboard_chart", BodyTarget.None, "", "Treatment documented") },
            { "tick_ward_item", new PerformanceSpec(PerformanceKind.Tick, "clipboard_chart", BodyTarget.None, "", "Checklist item") },
            { "checklist_item", new PerformanceSpec(PerformanceKind.Tick, "clipboard_chart", BodyTarget.None, "", "Checklist item") },
            { "prepare", new PerformanceSpec(PerformanceKind.Tick, "clipboard_chart", BodyTarget.None, "", "Prepared") },
            // records and results
            { "open_notes", Read("Reading the notes") }, { "assess_risk", Read("Risk assessment") }, { "assess_vte", Read("VTE assessment") }, { "compute_score", Read("Calculating the score") },
            { "order_investigation", Read("Investigation ordered") }, { "acknowledge_result", Read("Result acknowledged") }, { "interpret_imaging", Read("Reviewing the images") },
            { "interpret_result", Read("Interpreting the result") }, { "view_result", Read("Viewing the result") }, { "check_treatment_timing", Read("Checking the timing") }, { "check_station", Read("Checking the station") },
            // calls
            { "answer_phone", Call("Answering the phone") }, { "confirm_patient_on_call", Call("Confirming the patient") }, { "read_back", Call("Reading back") },
            { "request_anaesthetic_review", Call("Calling the anaesthetist") }, { "request_interpreter", Call("Requesting an interpreter") },
            // decisions
            { "decide_ready", Decide("Ready for theatre") }, { "declare_or_ready", Decide("Declared ready for theatre") }, { "declare_outcome", Decide("Outcome declared") },
            { "postpone", Decide("Surgery postponed") }, { "redirect", Decide("Patient redirected") }, { "hold_medicine", Decide("Medicine held") }, { "use_emergency_route", Decide("Emergency consent route") },
        };

        private static PerformanceSpec Talk(string role) => new PerformanceSpec(PerformanceKind.Converse, "", BodyTarget.None, role);
        private static PerformanceSpec Read(string title) => new PerformanceSpec(PerformanceKind.Review, "", BodyTarget.None, "", title);
        private static PerformanceSpec Call(string title) => new PerformanceSpec(PerformanceKind.Phone, "", BodyTarget.None, "", title);
        private static PerformanceSpec Decide(string title) => new PerformanceSpec(PerformanceKind.Decision, "", BodyTarget.None, "", title);

        public static IEnumerable<string> Verbs => Map.Keys;

        /// <summary>The performance of an action, or null when another view shows it (or it is not an action the trainee performs).</summary>
        public static PerformanceSpec For(SimAction action)
        {
            if (action == null || !Map.TryGetValue(action.Verb, out var spec)) return null;
            if (action.Verb == "perform_bedside_test" && action.Params.TryGetValue("test", out var test) && test != null && !test.Contains("glucose"))
                return new PerformanceSpec(PerformanceKind.Sample, "", BodyTarget.None, "patient", "Bedside test");          // a urine or pregnancy test: a sample pot, not a finger prick
            if (action.Verb == "examine" && action.Params.TryGetValue("region", out var region) && Views.PatientReactions.NeedsSittingUp(region))
                return new PerformanceSpec(PerformanceKind.Palpate, "stethoscope", BodyTarget.Chest, "patient", "Listening to the chest");
            return spec;
        }
    }
}
