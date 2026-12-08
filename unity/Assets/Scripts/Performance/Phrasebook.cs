using System;
using System.Collections.Generic;
using System.Linq;
using ProcSense.Core.Actions;

namespace ProcSense.VR.Performance
{
    /// <summary>
    /// What the trainee says when a conversational action is chosen from a menu: several natural ways of saying each, picked at random and never the same twice in a row, so a menu conversation does not read like a form.
    /// The words go to the dialogue service as the trainee's turn, so the character's answer (written by the model, grounded by the engine) follows what was actually said. Presentation only.
    /// </summary>
    public static class Phrasebook
    {
        private static readonly Dictionary<string, string[]> Lines = new Dictionary<string, string[]>
        {
            { "introduce_self", new[] { "Hello, I'm one of the doctors looking after you today.", "Hi there, I'm a member of the surgical team. How are you feeling?", "Good to meet you. I'm one of the doctors, I'll be getting you ready for your operation.", "Hello, I'm from the surgical team. Is it all right if I go through a few things with you?" } },
            { "ask_identity", new[] { "Could you tell me your full name and date of birth, please?", "Before we start, can you confirm your name and date of birth for me?", "Can I just check who I'm speaking to? Your full name and date of birth, please.", "What's your full name, and when were you born?" } },
            { "read_name_to_patient", new[] { "I have you down as this name here. Is that right?", "Let me read what's on your band. Does that sound correct to you?", "So the name I have is this one. Can you confirm it's yours?" } },
            { "confirm_identity", new[] { "Thank you, that matches your wristband and your notes.", "Great, everything matches up. Thank you.", "Perfect, your details agree with the band and the notes." } },
            { "ask_allergies", new[] { "Do you have any allergies to medicines, foods, or anything else?", "Are you allergic to anything at all, any medicines or latex for example?", "Has any medicine ever given you a bad reaction?", "Any allergies I should know about?" } },
            { "ask_allergy_reaction", new[] { "What happened when you reacted to it?", "Can you describe the reaction you had?", "How bad was the reaction? What did it do to you?" } },
            { "ask_reason_for_admission", new[] { "Can you tell me in your own words why you've come in today?", "What's brought you into hospital?", "What do you understand about why you're here today?" } },
            { "ask_responsible_adult", new[] { "Is there someone who can take you home and stay with you tonight?", "Who'll be looking after you once you go home?", "Do you have an adult who can collect you and stay with you for the first night?" } },
            { "ask_exam_permission", new[] { "Is it all right if I examine your tummy?", "Would you mind if I have a look and feel your abdomen?", "Can I examine you now? Tell me if anything hurts." } },
            { "ask_pain_score", new[] { "On a scale of nought to ten, how bad is the pain right now?", "How would you score your pain out of ten?", "If ten is the worst pain imaginable, where are you now?" } },
            { "assess_acvpu", new[] { "Can you hear me? Open your eyes for me.", "Hello, are you with me? Can you tell me where you are?", "Look at me for a moment. Do you know where you are?" } },
            { "offer_chaperone", new[] { "Would you like someone else in the room while I examine you?", "I can have a nurse with us during the examination if you'd prefer.", "Would you like a chaperone present?" } },
            { "check_capacity", new[] { "Can you tell me back what the operation involves and why we're doing it?", "In your own words, what are the main risks we talked about?", "What do you think would happen if you decided not to have the operation?" } },
            { "consent_discussion", new[] { "Let's talk through the operation, the benefits, the risks and the alternatives.", "I'd like to explain what the operation involves and what could go wrong, then answer your questions.", "Before you sign anything, let me go through the procedure and its risks with you." } },
            { "teach_back", new[] { "Just so I know I've explained it well, can you tell me what we're going to do?", "Can you explain back to me what the operation is for?", "Tell me in your own words what we've agreed." } },
            { "summarise", new[] { "So, to sum up what you've told me...", "Let me make sure I've got this right.", "Let me read back what I've understood." } },
            { "answer_question", new[] { "Good question, let me explain.", "That's a fair thing to ask.", "Let me answer that for you." } },
            { "report_mismatch", new[] { "The details on the band don't match the notes. We need to sort this out before anything else.", "There's a mismatch between the wristband and the records, can you help me check it?", "Stop, these details don't match. Can we re-check the identity?" } },
            { "request_wristband", new[] { "Could we get a correct wristband for this patient, please?", "This patient needs a new wristband. Can you arrange one?", "Can you print a wristband for this patient?" } },
            { "tell_anaesthetist", new[] { "I need to let you know about something I've found.", "There's something important you should know before the anaesthetic.", "Can I flag a concern with you about this patient?" } },
            { "say_concern", new[] { "I'm worried about this. I don't think we should go ahead yet.", "I have a concern I need to raise before we proceed.", "Can we pause? Something isn't right here." } },
            { "escalate", new[] { "I'd like a senior review of this patient now, please.", "I need to escalate this. Can you come and see the patient?", "This needs a senior opinion before we carry on." } },
            { "complete_time_out", new[] { "Let's do the time out. Everyone, please stop for a moment.", "Time out, please. Can we confirm the patient, the procedure and the site?", "Before we start, let's run through the time out together." } },
        };

        private static readonly Dictionary<string, string> LastPick = new Dictionary<string, string>();
        public static Random Dice = new Random();

        public static bool Has(string verb) => verb != null && (Lines.ContainsKey(verb) || Generated().ContainsKey(verb));

        /// <summary>One way of saying the action, different from the last one used for the same verb. For "ask" the topic is put into a question.</summary>
        /// <summary>Lines the live model wrote for the options on the card now (<see cref="TraineeLines"/>), by option id; each is used once.</summary>
        public static readonly Dictionary<string, string> Live = new Dictionary<string, string>();

        public static string Say(SimAction action, string fallbackLabel = "")
        {
            if (action == null) return fallbackLabel;
            string id = TraineeLines.IdOf(action.Verb, action.Params);
            if (Live.TryGetValue(id, out var live) && !string.IsNullOrWhiteSpace(live)) { Live.Remove(id); return live; }
            if (action.Verb == "ask")
            {
                string topic = action.Params.TryGetValue("topic", out var t) && !string.IsNullOrEmpty(t) ? t.Replace('_', ' ') : "that";
                return Pick("ask:" + topic, new[] { "Can you tell me about your " + topic + "?", "I'd like to ask about your " + topic + ".", "What can you tell me about your " + topic + "?", "Tell me a bit about your " + topic + ", please." });
            }
            var generated = Generated();
            if (generated.TryGetValue(action.Verb, out var many) && many.Length > 0) return Fill(Pick(action.Verb, many));
            return Lines.TryGetValue(action.Verb, out var options) ? Pick(action.Verb, options) : fallbackLabel;
        }

        private static SimAction _lastAction;
        private static string _lastSaid = "";

        /// <summary>The same words for the same action however many listeners ask (the dialogue request and the conversation card must show what was actually sent).</summary>
        public static string SayOnce(SimAction action, string fallbackLabel = "")
        {
            if (action != null && ReferenceEquals(action, _lastAction)) return _lastSaid;
            _lastAction = action;
            return _lastSaid = Say(action, fallbackLabel);
        }

        private static Dictionary<string, string[]> _generated;

        /// <summary>Eight or so wordings per conversation, in Resources/Performance/phrasebook.json: {name} is the patient's title and surname, {greeting} the time of day.
        /// Empty when the file is missing; the short lists above are then used.</summary>
        public static Dictionary<string, string[]> Generated()
        {
            if (_generated != null) return _generated;
            _generated = new Dictionary<string, string[]>();
            try
            {
                var asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>("Performance/phrasebook");
                if (asset != null && ProcSense.Core.Content.MiniJson.Parse(asset.text) is Dictionary<string, object> root)
                    foreach (var kv in root)
                        if (kv.Value is List<object> list) _generated[kv.Key] = list.OfType<string>().Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ProcSense] phrasebook not read: " + e.Message); }
            return _generated;
        }

        /// <summary>The patient's title and surname for {name} (from the case being played), and the time of day for {greeting}.</summary>
        public static Func<string> PatientName = () =>
        {
            var id = ProcSense.VR.Bridge.SimulationHost.Instance?.Session?.Case?.Identity;
            if (id == null || string.IsNullOrWhiteSpace(id.FullName)) return "";
            var parts = id.FullName.Trim().Split(' ');
            return string.IsNullOrWhiteSpace(id.Title) ? id.FullName.Trim() : id.Title.Trim().TrimEnd('.') + " " + parts[parts.Length - 1];
        };

        public static string Fill(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            int h = DateTime.Now.Hour;
            line = line.Replace("{greeting}", h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening");
            string name = line.Contains("{name}") ? PatientName() : "";
            if (string.IsNullOrEmpty(name)) line = line.Replace(", {name}", "").Replace(" {name},", ",").Replace("{name}, ", "").Replace(" {name}", "").Replace("{name}", "");
            else line = line.Replace("{name}", name);
            line = line.Trim();
            return line.Length > 0 ? char.ToUpperInvariant(line[0]) + line.Substring(1) : line;
        }

        private static string Pick(string key, string[] options)
        {
            if (options.Length == 0) return "";
            LastPick.TryGetValue(key, out var last);
            string pick = options[Dice.Next(options.Length)];
            if (options.Length > 1 && pick == last) pick = options[(Array.IndexOf(options, pick) + 1) % options.Length];
            LastPick[key] = pick;
            return pick;
        }
    }
}
