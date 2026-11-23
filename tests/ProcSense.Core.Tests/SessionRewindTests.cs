using System;
using System.IO;
using ProcSense.Core.Actions;
using ProcSense.Core.Content;
using ProcSense.Core.Flow;
using ProcSense.Core.Replay;
using ProcSense.Core.Workflow;
using Xunit;

namespace ProcSense.Core.Tests
{
    /// <summary>Guided practice: going back to before the last action gives exactly the earlier state and log, only in practice, and the result replays like any session.</summary>
    public class SessionRewindTests
    {
        private static Session Start(SessionMode mode)
        {
            var content = ContentLoader.Load(new FileContentReader(TestCase.ContentRoot), new[] { "VAR-S1-A" }, new[] { "VAR-S1-A" });
            var s = new Session(content.Cases["VAR-S1-A"], 42, mode, Subsystems.Default(content));
            s.Checker = new Session.CheckSource(content, () => Subsystems.Default(content));
            return s;
        }

        private static SimAction Act(string verb) => new SimAction(verb, "patient", Channel.Vr, new System.Collections.Generic.Dictionary<string, string>());

        [Fact]
        public void Going_back_one_action_gives_the_state_and_log_before_it()
        {
            var s = Start(SessionMode.Practice);
            s.Apply(Act("introduce_self"));
            s.Tick(4);
            s.Apply(Act("ask_identity"));
            string logBefore = s.Log.Hash(), stateBefore = s.Observable.Hash();
            s.Tick(4);
            s.Apply(Act("confirm_identity"));                                  // the "mistake"
            Assert.NotEqual(logBefore, s.Log.Hash());

            var back = SessionRewind.WithoutLast(s);
            Assert.Equal(logBefore, back.Log.Hash());
            Assert.Equal(stateBefore, back.Observable.Hash());
            Assert.NotNull(back.Checker);
            Assert.True(SessionFile.Replay(SessionFile.Write(back), back.Checker!.Content, back.Checker.Subsystems).Match, "the rewound session is a normal, replayable session");
        }

        [Fact]
        public void The_examination_never_goes_back_and_an_empty_log_has_nothing_to_undo()
        {
            var exam = Start(SessionMode.Assessment);
            exam.Apply(Act("introduce_self"));
            Assert.Equal(SessionRewind.NotPractice, Assert.Throws<InvalidOperationException>(() => SessionRewind.WithoutLast(exam)).Message);
            Assert.Equal(SessionRewind.NothingToUndo, Assert.Throws<InvalidOperationException>(() => SessionRewind.WithoutLast(Start(SessionMode.Practice))).Message);
        }
    }
}
