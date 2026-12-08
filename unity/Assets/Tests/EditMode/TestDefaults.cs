using NUnit.Framework;

/// <summary>
/// Defaults for every EditMode test (no namespace: NUnit applies it to the whole assembly). The tests check the state and the UI, not the pictures: the action performances and the rewritten patient replies are off,
/// and voice mode is allowed without a sign-in so the voice-mode tests can switch it on. The tests of those features set them back on themselves.
/// </summary>
[SetUpFixture]
public sealed class TestDefaults
{
    [OneTimeSetUp]
    public void Defaults()
    {
        ProcSense.VR.Performance.ActionPerformer.Enabled = false;
        ProcSense.VR.Audio.VoicePlayer.DynamicReplies = false;
        ProcSense.VR.Settings.InteractionMode.VoiceAllowed = () => true;
    }
}
