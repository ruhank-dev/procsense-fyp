using System;
using UnityEngine;

namespace ProcSense.VR.Voice
{
    /// <summary>
    /// The headset's own text-to-speech (Android's TextToSpeech), used when the voice service has no voice to give (the free hosted service runs no speech synthesis, DT-328): the character's line is still
    /// heard, in a pitch per role, and the subtitle shows as always. Not available in the Editor or on a device without a speech engine; then <see cref="Speak"/> returns 0 and only the subtitle shows.
    /// </summary>
    public static class DeviceSpeech
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject _tts;
        private static bool _ready, _failed;
        private static int _id;

        private sealed class InitListener : AndroidJavaProxy
        {
            public InitListener() : base("android.speech.tts.TextToSpeech$OnInitListener") { }
            public void onInit(int status) { _ready = status == 0; _failed = status != 0; }
        }

        public static void Warm()
        {
            if (_tts != null || _failed) return;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    _tts = new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, new InitListener());
                }
            }
            catch (Exception e) { _failed = true; Debug.LogWarning("[ProcSense] device speech unavailable: " + e.Message); }
        }
#else
        public static void Warm() { }
#endif

        /// <summary>Speaks the line now (replacing any line still playing); returns about how many seconds it takes, or 0 when the device cannot speak.</summary>
        public static float Speak(string text, string role, string sex)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0f;
#if UNITY_ANDROID && !UNITY_EDITOR
            Warm();
            if (!_ready || _tts == null) return 0f;
            try
            {
                float pitch = role == "patient" ? (sex == "F" ? 1.15f : .9f) : role == "nurse" ? 1.1f : .95f;
                _tts.Call<int>("setPitch", pitch);
                _tts.Call<int>("setSpeechRate", .95f);
                using (var none = new AndroidJavaObject("android.os.Bundle")) _tts.Call<int>("speak", text, 0, none, "procsense-" + (++_id));   // QUEUE_FLUSH: a new line cuts the old one; a real Bundle, as JNI cannot match a null argument to it
                return Seconds(text);
            }
            catch (Exception e) { Debug.LogWarning("[ProcSense] device speech failed: " + e.Message); return 0f; }
#else
            return 0f;
#endif
        }

        /// <summary>About how long a line takes to say (2.6 words a second, at least a second).</summary>
        public static float Seconds(string text) => Mathf.Max(1f, text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length / 2.6f);
    }
}
