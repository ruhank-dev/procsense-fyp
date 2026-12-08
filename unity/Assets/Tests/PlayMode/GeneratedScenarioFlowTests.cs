using System.Collections;
using System.IO;
using NUnit.Framework;
using ProcSense.Core;
using ProcSense.Core.Content;
using ProcSense.Core.Flow;
using ProcSense.VR.Bridge;
using ProcSense.VR.Content;
using ProcSense.VR.Flow;
using ProcSense.VR.Sync;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProcSense.Tests.PlayMode
{
    /// <summary>
    /// P3-SCN-06: in training the trainee may choose generated cases; the briefing then fetches a scenario package of the procedure's family and level and briefs it with its source, or keeps the
    /// authored case and says why when the service cannot give one (offline). The examination never offers it.
    /// </summary>
    public class GeneratedScenarioFlowTests
    {
        private static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        private static string Package => File.ReadAllText(Path.Combine(Repo, "tests", "fixtures", "generated", "GEN-S1-0003-001.package.json"));
        private static IContentReader Real() => new CompositeContentReader(new FileContentReader(Path.Combine(Repo, "content")), new FileContentReader(Path.Combine(Repo, "tests", "fixtures")));

        private SimulationHost _host;
        private MenuFlow _flow;

        [SetUp]
        public void SetUp()
        {
            ModeChoice.Reset();
            TestHostHygiene.DestroyLeftoverHost();
            SimulationHost.SessionsDirectoryOverride = Path.Combine(Application.temporaryCachePath, "gen_flow_tests");
            _host = new GameObject("gen host").AddComponent<SimulationHost>();
            _host.AutoTick = false;
            _host.SaveLogOnDestroy = false;
            _flow = new MenuFlow(_host, UnityContentReader.ForThisPlatform(), () => 11UL) { EndSessionOnSubmit = false };
            _flow.SignedIn();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_host.gameObject);
            ModeChoice.Reset();
            SimulationHost.SessionsDirectoryOverride = null;
        }

        private void ToBriefing(SessionMode mode, CaseSource source)
        {
            Assert.IsTrue(_flow.ChooseMode(mode));
            _flow.SetSource(source);
            Assert.IsTrue(_flow.ChooseSurgery("cholecystectomy", TrainingLevel.Beginner), _flow.Message);
        }

        [UnityTest]
        public IEnumerator Online_the_briefing_plays_the_generated_package_and_says_so()
        {
            string asked = null;
            _flow.Fetch = (family, level, seed, done) =>
            {
                asked = family + "/" + level;
                string hash = _host.StartFromPackage(Package, seed, SessionMode.Practice, Real());
                done(new PackageStart { Started = true, Hash = hash, CaseId = new ScenarioPackageReader(Package).CaseId });
                return Nothing();
            };
            ToBriefing(SessionMode.Practice, CaseSource.Generated);
            yield return _flow.Generate();
            Assert.AreEqual("S1/beginner", asked, "the procedure's family and the chosen level");
            Assert.AreEqual(CaseSource.Generated, _flow.Plan.Source);
            Assert.AreEqual(_host.Session.Case.Id, _flow.Plan.CaseId);
            StringAssert.StartsWith("Generated scenario GEN-", _flow.SourceLine);
            Assert.IsTrue(_flow.Begin(), "and it plays");
        }

        [UnityTest]
        public IEnumerator Offline_the_authored_case_plays_and_the_briefing_says_why()
        {
            _flow.Fetch = (family, level, seed, done) => { done(new PackageStart { Message = "Cannot reach the service right now.", PlayAuthoredInstead = true }); return Nothing(); };
            ToBriefing(SessionMode.Practice, CaseSource.Generated);
            var authored = _flow.Plan.CaseId;
            yield return _flow.Generate();
            Assert.AreEqual(CaseSource.Authored, _flow.Plan.Source);
            Assert.AreEqual(authored, _flow.Plan.CaseId, "the authored case is kept");
            StringAssert.EndsWith("The authored case is playing.", _flow.SourceLine);
            StringAssert.StartsWith("Cannot reach the service", _flow.SourceLine);
        }

        [UnityTest]
        public IEnumerator The_examination_plays_a_generated_case_and_gives_no_hint_about_it()   // ADR-0033
        {
            _flow.Fetch = (family, level, seed, done) =>
            {
                string hash = _host.StartFromPackage(Package, seed, SessionMode.Assessment, Real());
                done(new PackageStart { Started = true, Hash = hash, CaseId = new ScenarioPackageReader(Package).CaseId, Focus = new[] { "consent" } });
                return Nothing();
            };
            ToBriefing(SessionMode.Assessment, CaseSource.Generated);
            yield return _flow.Generate();
            Assert.AreEqual(SessionMode.Assessment, _flow.Plan.Mode);
            Assert.AreEqual(CaseSource.Generated, _flow.Plan.Source);
            StringAssert.DoesNotContain("consent", _flow.SourceLine);
            Assert.IsNull(ProcSense.VR.UI.Training.TrainingPaths.Current.For(_flow.Plan.CaseId), "no step list in the examination");
            Assert.IsTrue(_flow.Begin());
        }

        [Test]
        public void An_interrupted_session_on_a_generated_case_is_offered_again_and_resumes_with_its_package()
        {
            _host.StartFromPackage(Package, 7, SessionMode.Practice, Real());
            Assert.IsTrue(_host.Apply(new ProcSense.Core.Actions.SimAction("introduce_self", "", ProcSense.Core.Actions.Channel.Vr)).Accepted);
            var hash = _host.PackageHash;
            var id = _host.Session.Case.Id;
            Assert.IsNotNull(_host.SaveSessionLog());
            _flow.FindInterrupted();
            Assert.IsNotNull(_flow.Interrupted, "the saved session is offered");
            Assert.IsTrue(_flow.Resume(), _flow.Message);
            Assert.AreEqual(id, _host.Session.Case.Id);
            Assert.AreEqual(hash, _host.PackageHash, "the next save names the same package, so the server can replay it");
            Assert.AreEqual(CaseSource.Generated, _flow.Plan.Source);
        }

        [Test]
        public void The_patient_of_a_generated_case_answers_from_that_case()
        {
            _host.StartFromPackage(Package, 7, SessionMode.Practice, Real());
            var voice = new GameObject("voice").AddComponent<ProcSense.VR.Audio.VoicePlayer>();
            try
            {
                voice.Attach(_host);
                var file = _host.Content.CaseFiles[_host.Session.Case.Id];
                _host.Apply(new ProcSense.Core.Actions.SimAction("introduce_self", "", ProcSense.Core.Actions.Channel.Vr));
                Assert.IsTrue(_host.Apply(new ProcSense.Core.Actions.SimAction("ask_identity", "", ProcSense.Core.Actions.Channel.Vr)).Accepted);
                var line = System.Linq.Enumerable.Single(voice.Catalog.Lines, l => l.Case == file.Id && l.Id.EndsWith("-IDENTITY"));
                Assert.AreEqual(file.SpokenIdentityAnswer, line.Text);
            }
            finally { Object.DestroyImmediate(voice.gameObject); }
        }

        [Test]
        public void A_generated_case_is_scored_out_of_100_against_the_run_its_package_was_proved_with()
        {
            var text = System.Text.RegularExpressions.Regex.Replace(Package, "\"quality\"\\s*:\\s*\\{","\"quality\": {\"proof\": {\"credits\": 20, \"assessment_credits\": 20}, ");
            StringAssert.Contains("\"proof\"", text, "the fixture has a quality block");
            _flow.Fetch = (family, level, seed, done) =>
            {
                string hash = _host.StartFromPackage(text, seed, SessionMode.Assessment, Real());
                done(new PackageStart { Started = true, Hash = hash, CaseId = new ScenarioPackageReader(text).CaseId });
                return Nothing();
            };
            ToBriefing(SessionMode.Assessment, CaseSource.Generated);
            var fetching = _flow.Generate();
            while (fetching.MoveNext()) { }
            Assert.IsTrue(_flow.Begin(), _flow.Message);
            Assert.IsTrue(_flow.Submit(abandoned: true).Accepted);
            Assert.IsNotNull(_flow.Summary.Grade, "no score for a generated case");
        }

        [Test]
        public void Sign_in_for_generated_switches_the_source_only_when_a_person_really_signed_in()
        {
            ProcSense.VR.Auth.AuthService.Clear();
            int opened = 0;
            _flow.OpenSignIn = closed => { opened++; closed(); };   // the screen was closed without signing in
            _flow.SignInForGenerated();
            Assert.AreEqual(1, opened);
            Assert.AreEqual(CaseSource.Authored, _flow.Source);
            StringAssert.Contains("Not signed in", _flow.Message);
        }

        private static IEnumerator Nothing() { yield break; }
    }
}
