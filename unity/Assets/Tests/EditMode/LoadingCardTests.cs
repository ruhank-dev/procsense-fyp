using NUnit.Framework;
using ProcSense.VR.Boot;

namespace ProcSense.Tests.EditMode
{
    /// <summary>P3-MNU-06: the loading card shows the load's real progress, never moves backwards, and is gone once hidden.</summary>
    public class LoadingCardTests
    {
        [TearDown] public void Clean() => LoadingCard.Hide();

        [Test]
        public void The_card_shows_title_and_percent_never_goes_backwards_and_hides()
        {
            var card = LoadingCard.Show("Preparing the hospital");
            Assert.AreSame(card, LoadingCard.Current);
            Assert.AreEqual("Preparing the hospital", card.Title);
            Assert.AreEqual("0%", card.Percent);
            Assert.That(card.Tip, Is.Not.Empty);
            card.Set(.42f);
            Assert.AreEqual("42%", card.Percent);
            card.Set(.30f);                                   // a later load reporting less must not pull the bar back
            Assert.AreEqual("42%", card.Percent);
            card.Set(1.4f);
            Assert.AreEqual("100%", card.Percent);
            Assert.AreSame(card, LoadingCard.Show("Still loading"), "showing again retitles the same card");
            LoadingCard.Hide();
            Assert.IsNull(LoadingCard.Current);
            LoadingCard.Hide();                               // safe with nothing showing
        }
    }
}
