using System.Linq;
using ProcSense.Core.Observation;
using TMPro;
using UnityEngine;

namespace ProcSense.VR.Views
{
    /// <summary>Small equipment surfaces display only permitted Core observations.</summary>
    public sealed class EquipmentSurfaceView : StateView
    {
        public enum Surface { Monitor, Pump, Identity, Temperature }
        [SerializeField] private Surface surface;
        [SerializeField] private TMP_Text label;
        public string DisplayText => label != null ? label.text : "";
        public Surface Kind => surface;

        public void Configure(Surface value, TMP_Text text)
        {
            surface = value;
            label = text;
        }

        protected override void Render(ObservableState state)
        {
            if (surface == Surface.Temperature)
            {
                var reading = state.Vitals.FirstOrDefault(v => v.Name == "temperature_c");
                SetText(label, (reading == null ? "--.-" : reading.Value) + " C");
                return;
            }
            if (surface == Surface.Pump)
            {
                SetText(label, "STANDBY");
                return;
            }
            if (surface == Surface.Identity)
            {
                SetText(label, state.Wristband == null ? "READ WRISTBAND" :
                    state.Wristband.NameText + "\n" + state.Wristband.DobText + "\n" + state.Wristband.MrnText);
                return;
            }
            string Reading(string name, string unit)
            {
                var value = state.Vitals.FirstOrDefault(v => v.Name == name);
                return value == null ? "--" : value.Value + unit;
            }
            // Quest test 1 Dec 2026: "I connect the cuff and nothing is shown". BP stays --/-- until a measurement (as on a real monitor), so the screen now says what is happening:
            // the cuff is on and waits for "Measure BP", or it is measuring. Read from the session log (attach/detach and measure actions), no clinical state is invented.
            string bp = Reading("systolic_bp", "") + "/" + Reading("diastolic_bp", " mmHg");
            var log = ProcSense.VR.Bridge.SimulationHost.Instance?.Session?.Log?.Entries;
            if (log != null)
            {
                bool cuffOn = false; long measureStep = -1;
                foreach (var e in log)
                {
                    if (!e.Accepted) continue;
                    if ((e.Verb == "attach_sensor" || e.Verb == "detach_sensor") && e.Params != null && e.Params.TryGetValue("sensor", out var sensor) && sensor == "nibp_cuff") cuffOn = e.Verb == "attach_sensor";
                    if (e.Verb == "measure_nibp") measureStep = e.Step;
                }
                var sys = state.Vitals.FirstOrDefault(v => v.Name == "systolic_bp");
                var measured = ProcSense.VR.Bridge.SimulationHost.Instance.Session.Patient.Physiological.Measured;
                bool measuring = measureStep >= 0 && (!measured.TryGetValue("systolic_bp", out var lastBp) || lastBp.AtStep < measureStep);
                if (cuffOn && measuring) bp = "measuring...";
                else if (cuffOn && sys == null) bp = "cuff on - press Measure BP";
                else if (!cuffOn && sys == null) bp = "--/-- (no cuff)";
            }
            SetText(label, "SpO2   " + Reading("spo2", "%") + "\nPULSE  " + Reading("heart_rate", " bpm") +
                "\nBP     " + bp +
                "\nTEMP   " + Reading("temperature_c", " C"));
        }
    }
}
