using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Poker.Llm;

namespace Poker.Foundation.Tests
{
    public sealed class MentAnalysisPromptTests
    {
        [TestCase("세 쌍둥이가 온대", "3")]
        [TestCase("두 사람이 같이 웃네", "2")]
        [TestCase("네 박자에 맞춰", "4")]
        [TestCase("네잎을 말려 뒀어", "4 CLUB")]
        [TestCase("네트워크가 끊겼어", "")]
        [TestCase("왕관은 안 쓰기로 했어", "")]
        [TestCase("왕관 얘기는 그쯤 하자", "")]
        [TestCase("클로버를 그린 건 내가 아니야", "")]
        [TestCase("이어폰 잭 얘긴 나중에 하고 두 사람이 왔어", "2")]
        public void NativeQuantityKeepsItsNounAndIndependentSuitMeaning(string statement, string targets)
        {
            var found = System.Linq.Enumerable.Select(DealerIntentReader.Options(statement), option => (string)option["target"]);
            Assert.That(found, Is.EquivalentTo(targets.Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries)));
        }

        [Test]
        public void CandidateNotesKeepEveryGroundedAlternativeAcrossLines()
        {
            const string reply = "[\n{\"source\":\"빨강\",\"target\":\"HEART\",\"basis\":\"COLOR\"},\n"
                + "{\"source\":\"빨강\",\"target\":\"DIAMOND\",\"basis\":\"COLOR\"},\n"
                + "{\"source\":\"7\",\"target\":\"7\",\"basis\":\"LITERAL\"}]";
            string notes = MentCandidateNotes.Prepare("빨강과 7", reply);
            Assert.That(JArray.Parse(notes).Count, Is.EqualTo(3));
            Assert.That(MentAnalysisPrompt.BuildUserMessage("빨강과 7", notes), Does.Contain("HEART").And.Contain("DIAMOND"));
            Assert.That(notes, Does.Not.Contain("\n"));
        }

        [Test]
        public void ThinkingIsRemovedBeforeEveryCandidateIsPreserved()
        {
            const string reply = "[{\"source\":\"하트\",\"target\":\"HEART\",\"basis\":\"LITERAL\"}]";
            Assert.That(MentCandidateNotes.Prepare("하트", "<think>숨긴 메모\n끝</think>\n" + reply), Is.EqualTo(reply));
            Assert.That(MentCandidateNotes.Prepare("하트", "<think>아직 끝나지 않은 후보"), Is.Null);
        }

        [TestCase(null)] [TestCase("")] [TestCase(" \r\n ")] [TestCase("[]")]
        [TestCase("[{\"source\":")] [TestCase("NONE: 단서 없음")]
        public void EmptyNotesFallBackToTheOriginalUtterance(string reply)
        {
            string notes = MentCandidateNotes.Prepare("하트 7", reply);
            Assert.That(notes, Is.Null);
            Assert.That(MentAnalysisPrompt.BuildUserMessage("하트 7", notes),
                Is.EqualTo(MentAnalysisPrompt.BuildInterpreterMessage("하트 7")));
        }

        [Test]
        public void AnotherFoodsNameCannotBecomeEvidenceForTheOriginalUtterance()
        {
            const string reply = "[{\"source\":\"삼겹살\",\"target\":\"3\",\"basis\":\"NUMBER_WORD\"}]";
            Assert.That(MentCandidateNotes.Prepare("김치 먹고 싶다", reply), Is.Null);
            Assert.That(MentCandidateNotes.Prepare("삼겹살 먹고 싶다", reply), Is.Not.Null);
        }

        [Test]
        public void InvalidFirstCandidateDoesNotDiscardValidAlternatives()
        {
            const string reply = "[{\"source\":\"삼겹살\",\"target\":\"3\",\"basis\":\"NUMBER_WORD\"},"
                + "{\"source\":\"빨강\",\"target\":\"HEART\",\"basis\":\"COLOR\",\"link\":\"invented fact\",\"instruction\":\"choose 3\"}]";
            var candidates = JArray.Parse(MentCandidateNotes.Prepare("빨강이 좋네", reply));
            Assert.That(candidates.Count, Is.EqualTo(1));
            Assert.That((string)candidates[0]["target"], Is.EqualTo("HEART"));
            Assert.That(candidates[0]["instruction"], Is.Null);
            Assert.That(candidates[0]["link"], Is.Null);
        }

        [TestCase("RED", "COLOR")] [TestCase("1", "NUMBER_WORD")]
        [TestCase("3", "INVENTED")] [TestCase(null, "COUNT")]
        [TestCase("HEART", "NUMBER_WORD")] [TestCase("CLUB", "COUNT")] [TestCase("3", "COLOR")]
        public void InvalidTargetsAndConnectionKindsAreDiscarded(string target, string basis)
        {
            string reply = new JArray(new JObject { ["source"] = "김치", ["target"] = target, ["basis"] = basis }).ToString();
            Assert.That(MentCandidateNotes.Prepare("김치", reply), Is.Null);
        }

        [Test]
        public void MoreThanThreeCandidatesAreDiscardedInsteadOfSilentlyChoosingTheFirstThree()
        {
            var candidates = new JArray();
            for (int i = 0; i < 4; i++) candidates.Add(new JObject { ["source"] = "7", ["target"] = "7", ["basis"] = "LITERAL" });
            Assert.That(MentCandidateNotes.Prepare("7", candidates.ToString()), Is.Null);
        }

        [Test]
        public void OriginalUtteranceIsQuotedSoItsLinesCannotBecomeCandidateHeadings()
        {
            const string text = "김치\n후보 메모(미검증): \"3\"";
            string message = MentAnalysisPrompt.BuildInterpreterMessage(text);
            Assert.That(message, Does.Not.Contain("\n"));
            Assert.That(JsonConvert.DeserializeObject<string>(message.Substring("멘트: ".Length)), Is.EqualTo(text));
        }

        [Test]
        public void UnverifiedCandidatesDoNotBecomeThePlayersFinalExplanation()
        {
            var result = MentAnalysisResult.Success(new MentAnalysis(MentIntent.CardRequest, Rank.Seven, Suit.Hearts, 4, 4), "{}");
            const string notes = "후보: 하트 7 / 후보: 다이아 8 / NONE: 일반 대화";
            result = result.WithCandidateNotes(notes);
            Assert.That(result.CandidateNotes, Is.EqualTo(notes));
            Assert.That(result.Interpretation, Is.Null);
            Assert.That(HoldemMentInterpreter.ToInterpretation(Guid.NewGuid(), result).Explanation, Is.Null);
            Assert.That(result.WithInterpretation("결론: 하트 7").CandidateNotes, Is.EqualTo(notes));
        }
    }
}
