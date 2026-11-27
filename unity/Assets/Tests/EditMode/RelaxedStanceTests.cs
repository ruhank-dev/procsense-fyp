using NUnit.Framework;
using ProcSense.VR.Views;

namespace ProcSense.Tests.EditMode
{
    public class RelaxedStanceTests
    {
        [Test]
        public void ArmsComeDownAndForwardWithinRange()
        {
            Assert.That(RelaxedStance.Adjust("Right Arm Down-Up", -.48f), Is.EqualTo(-.74f).Within(1e-4));
            Assert.That(RelaxedStance.Adjust("Left Arm Down-Up", -.9f), Is.EqualTo(-1f));
            Assert.That(RelaxedStance.Adjust("Right Arm Front-Back", .22f), Is.EqualTo(.62f).Within(1e-4));
            Assert.That(RelaxedStance.Adjust("Right Shoulder Front-Back", 1.72f), Is.EqualTo(RelaxedStance.ShoulderFrontMax));
        }

        [Test]
        public void FistsOpenToALooseCurlAndOpenHandsStayOpen()
        {
            Assert.That(RelaxedStance.Adjust("Right Index 1 Stretched", -.9f), Is.EqualTo(RelaxedStance.FingerOpen));
            Assert.That(RelaxedStance.Adjust("Right Thumb 1 Stretched", -2f), Is.EqualTo(RelaxedStance.ThumbOpen));
            Assert.That(RelaxedStance.Adjust("Left Middle 2 Stretched", .8f), Is.EqualTo(.8f));
        }

        [Test]
        public void OtherMusclesAreUntouched()
        {
            Assert.That(RelaxedStance.Adjust("Neck Nod Down-Up", .3f), Is.EqualTo(.3f));
            Assert.That(RelaxedStance.Adjust("Left Upper Leg In-Out", .22f), Is.EqualTo(RelaxedStance.LegInOutMax));
        }
    }
}
