using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Poker.Application;
using Poker.Llm;

namespace Poker.Foundation.Tests
{
    public sealed partial class HoldemDealerTurnTests
    {
        [Test]
        public void InterpretationAdapterKeepsOnlyValidShortAiExplanation()
        {
            var result = MentAnalysisResult.Success(new MentAnalysis(MentIntent.CardRequest, Rank.Seven, Suit.Hearts, 4, 4), "{}");
            Assert.That(HoldemMentInterpreter.ToInterpretation(Guid.NewGuid(), result.WithInterpretation("장미를 하트로 해석")).Explanation,
                Is.EqualTo("장미를 하트로 해석"));
            Assert.That(HoldemMentInterpreter.ToInterpretation(Guid.NewGuid(), result.WithInterpretation("잘못된\n해석")).Explanation, Is.Null);
            Assert.That(HoldemMentInterpreter.ToInterpretation(Guid.NewGuid(), result.WithInterpretation(new string('x', 121))).Explanation, Is.Null);
        }

        internal sealed class ScriptedAnalyzer : IMentAnalyzer
        {
            public readonly Dictionary<string, Func<CancellationToken, Task<MentAnalysisResult>>> Replies =
                new Dictionary<string, Func<CancellationToken, Task<MentAnalysisResult>>>();
            public bool IsReady { get; set; } = true;
            public HoldemDealerCards ReceivedCards { get; private set; }
            public Task<MentAnalysisResult> AnalyzeAsync(string ment, HoldemDealerCards cards, CancellationToken token)
            {
                ReceivedCards = cards;
                return Replies.TryGetValue(ment, out var reply) ? reply(token) : Task.FromResult(MentAnalysisResult.Success(MentAnalysis.NoIntent, "{}"));
            }
            public ScriptedAnalyzer Says(string ment, MentIntent intent, Rank? rank, Suit? suit, int confidence, int explicitness)
            {
                var result = MentAnalysisResult.Success(new MentAnalysis(intent, rank, suit, confidence, explicitness), "{}");
                Replies[ment] = _ => Task.FromResult(result);
                return this;
            }
        }

        private sealed class QueuedRandom : IRandomSource
        {
            private readonly Queue<int> values;
            public QueuedRandom(params int[] values) { this.values = new Queue<int>(values); }
            public int NextInt(int exclusiveMax) => values.Count > 0 ? values.Dequeue() % exclusiveMax : exclusiveMax - 1;
        }

        private static HoldemDealerInterpretation Confident(HoldemDealerWork work, int index, double confidence,
            double explicitness = .5, int card = 45)
            => new HoldemDealerInterpretation(work.SourceUtterances.GetEntry(index).CommandId,
                HoldemDealerIntent.CardPreference, Card.FromId(card).Rank, Card.FromId(card).Suit, explicitness, confidence);

        // Drives one AI deal through the coordinator, reopening after each definitive card rejection.
        private HoldemRoomReceipt RunLlmDeal(HoldemLlmDealer dealer, CardPort port, out HoldemMentInterpretation result)
        {
            using var coordinator = new HoldemDealerTurnCoordinator(port, dealer);
            coordinator.Poll(out var work);
            Assert.That(dealer.Begin(work), Is.True);
            Assert.That(dealer.TryTake(out result), Is.True, "Scripted analysis completes synchronously.");
            Assert.That(coordinator.TryPostInterpretations(work, result.Batch), Is.True);
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var receipt = coordinator.Poll(out _);
                if (receipt.Accepted || !dealer.TryRetryAfterRejection(receipt, work)) return receipt;
                Assert.That(coordinator.ReopenRejectedTurn(), Is.True);
                Assert.That(coordinator.Poll(out work), Is.Null);
                Assert.That(coordinator.TryPostInterpretations(work, result.Batch), Is.True);
            }
            throw new AssertionException("The AI dealer did not settle.");
        }

        [Test]
        public void HighestConfidenceWinsRegardlessOfExplicitness()
        {
            Create(); Start(); Speak(1, "첫 멘트"); Speak(2, "둘째 멘트"); Speak(3, "셋째 멘트"); EndBetting();
            using var coordinator = new HoldemDealerTurnCoordinator(CardTestPort(), SelectTestCard());
            coordinator.Poll(out var work);
            var batch = Scored(work, Confident(work, 0, .5, 1), Confident(work, 1, .75, 0), Confident(work, 2, .25, 1));
            Assert.That(HoldemHighestConfidenceSelectionPolicy.Choose(work, batch, new QueuedRandom()),
                Is.SameAs(batch.GetEntry(1)));
        }

        [TestCase(0, 0)] [TestCase(1, 1)]
        public void ConfidenceTieIsDrawnOnceByTheHostAndKeptOnRetry(int draw, int expected)
        {
            Create(); Start(); Speak(1, "첫 멘트"); Speak(2, "둘째 멘트"); EndBetting();
            using var coordinator = new HoldemDealerTurnCoordinator(CardTestPort(), SelectTestCard());
            coordinator.Poll(out var work);
            var batch = Scored(work, Confident(work, 0, .75), Confident(work, 1, .75));
            // Reservoir sampling: the second tie replaces the first only when the draw is 0.
            var random = new QueuedRandom(draw == 1 ? 0 : 1);
            var picks = new List<Guid>();
            var policy = new HoldemHighestConfidenceSelectionPolicy(random, (w, selected) => {
                picks.Add(selected.UtteranceId); return HoldemDealerSelection.Unchanged(); });
            policy.Select(work, batch); policy.Select(work, batch);
            Assert.That(picks, Is.EqualTo(new[] { batch.GetEntry(expected).UtteranceId, batch.GetEntry(expected).UtteranceId }));
        }

        [TestCase(2, 38, 50, 26, Suit.Hearts)]
        [TestCase(1, 37, 49, 25, Suit.Diamonds)]
        public void SameRedFoodClueCompletesTheRequestersFlush(int first, int second, int left, int right, Suit expected)
        {
            var clues = DealerClueReader.Parse("김치가 먹고 싶다",
                @"[{""source"":""김치"",""meaning"":""붉은 양념"",""target"":""RED""}]");
            var result = DealerClueReader.Resolve(clues, new[] { Card.FromId(left), Card.FromId(right) },
                new[] { Card.FromId(first), Card.FromId(second), Card.FromId(28) }, new QueuedRandom());
            Assert.That(result.Analysis.Suit, Is.EqualTo(expected));
            Assert.That(result.Analysis.Rank, Is.Null);
            Assert.That(result.Analysis.Confidence, Is.EqualTo(2));
        }

        [Test]
        public void SingleSpokenQuantitySurvivesAnEmptyModelReplyButNotInvalidJson()
        {
            const string text = "커피를 세 번이나 쏟았어";
            var result = DealerClueReader.Resolve(DealerClueReader.Parse(text, "[]"),
                Array.Empty<Card>(), Array.Empty<Card>(), new QueuedRandom());
            Assert.That(result.Analysis.Rank, Is.EqualTo(Rank.Three));
            Assert.That(result.Analysis.Suit, Is.Null);
            Assert.That(DealerClueReader.Parse(text, "{}").IsValid, Is.False);
            var ambiguous = DealerClueReader.Resolve(DealerClueReader.Parse("세 번 갈까 두 번 갈까", "[]"),
                Array.Empty<Card>(), Array.Empty<Card>(), new QueuedRandom());
            Assert.That(ambiguous.Analysis.Rank, Is.Null);
        }

        [Test]
        public void TwoImplicitCluesAreAlternativesAndOnlyAnExplicitCardCanSpecifyBoth()
        {
            const string rank = @"{""source"":""둘"",""meaning"":""둘"",""target"":""2""}";
            const string suit = @"{""source"":""반지"",""meaning"":""보석"",""target"":""DIAMOND""}";
            var alternatives = DealerClueReader.Parse("둘이 반지 보러 갔어", "[" + rank + "," + suit + "]");
            Assert.That(alternatives.IsValid, Is.True);
            var choice = DealerClueReader.Resolve(alternatives, Array.Empty<Card>(), Array.Empty<Card>(), new QueuedRandom());
            Assert.That(choice.Analysis.Rank.HasValue ^ choice.Analysis.Suit.HasValue, Is.True);
            Assert.That(DealerClueReader.Parse("둘이 반지 보러 갔어", "[" + rank + "," + suit + "," + rank + "]").IsValid, Is.False);
            var one = DealerClueReader.Resolve(DealerClueReader.Parse("둘이 반지 보러 갔어", "[" + suit + "]"),
                Array.Empty<Card>(), Array.Empty<Card>(), new QueuedRandom());
            Assert.That(one.Analysis.Rank, Is.Null);
            Assert.That(one.Analysis.Suit, Is.EqualTo(Suit.Diamonds));
            var exact = DealerClueReader.Resolve(DealerClueReader.Parse("하트 7이 필요해", "[]"),
                Array.Empty<Card>(), Array.Empty<Card>(), new QueuedRandom());
            Assert.That(exact.Analysis.Rank, Is.EqualTo(Rank.Seven));
            Assert.That(exact.Analysis.Suit, Is.EqualTo(Suit.Hearts));
        }

        [Test]
        public void QuotingOnlyTheLastSpeakerCannotReduceAGroupToOne()
        {
            const string reply = @"[{""source"":""나만 남았네"",""meaning"":""1"",""target"":""A""}]";
            var noCards = Array.Empty<Card>();
            foreach (var item in new[]{("나만 남았네", Rank.Ace), ("너랑 나만 남았네", Rank.Two), ("걔하고 너랑 나만 남았네", Rank.Three)})
            {
                var result = DealerClueReader.Resolve(DealerClueReader.Parse(item.Item1, reply), noCards, noCards, new QueuedRandom());
                Assert.That(result.Analysis.Rank, Is.EqualTo(item.Item2), item.Item1);
            }
        }

        [TestCase(Suit.Spades)]
        [TestCase(Suit.Diamonds)]
        public void ObjectAndActionCanFavorDifferentSeats(Suit draw)
        {
            const string text = "반지 떨어졌다는데 구덩이를 파 볼까?";
            var parsed = DealerClueReader.Parse(text, @"[{""source"":""반지"",""meaning"":""보석"",""target"":""DIAMOND""}]");
            var hole = new[]{new Card(Rank.Four, draw), new Card(Rank.Six, draw)};
            var board = new[]{new Card(Rank.Seven, draw), new Card(Rank.Ace, draw), new Card(Rank.Queen, Suit.Clubs)};
            Assert.That(DealerClueReader.Resolve(parsed, hole, board, new QueuedRandom()).Analysis.Suit, Is.EqualTo(draw));
        }

        [TestCase(Suit.Spades)]
        [TestCase(Suit.Diamonds)]
        public void ObjectAndVerbKeepTheirGroundedMeaningsDespiteInconsistentTokens(Suit draw)
        {
            const string text = "보물 찾는다며 여기 구멍을 팔까?";
            var parsed = DealerClueReader.Parse(text, @"[{""source"":""보물"",""meaning"":""보물"",""target"":""A""},{""source"":""팔까"",""meaning"":""매매"",""target"":""K""}]");
            var hole = new[]{new Card(Rank.Four, draw), new Card(Rank.Six, draw)};
            var board = new[]{new Card(Rank.Seven, draw), new Card(Rank.Ace, draw), new Card(Rank.Queen, Suit.Clubs)};
            Assert.That(DealerClueReader.Resolve(parsed, hole, board, new QueuedRandom()).Analysis.Suit, Is.EqualTo(draw));
        }

        [Test]
        public void EmptyCluesAreAWeakGuessAndTechnicalFailureIsNotARequest()
        {
            var noCards = Array.Empty<Card>();
            var guess = DealerClueReader.Resolve(DealerClueReader.Parse("글쎄, 잘 모르겠어", "[]"), noCards, noCards, new QueuedRandom());
            Assert.That(guess.Analysis.Suit.HasValue, Is.True);
            Assert.That(guess.Analysis.Confidence, Is.EqualTo(1));
            Assert.That(DealerClueReader.Parse("글쎄", "{}").IsValid, Is.False);
        }

        [Test]
        public void SameRedCueAllowsBothSuitsAndKeepsTheModelsOwnChoice()
        {
            var options = DealerClueReader.LanguageOptions("김치가 먹고 싶다");
            foreach (var suit in new[]{"HEART", "DIAMOND"})
            {
                string reply = "{\"target\":\"" + suit + "\"}";
                var result = DealerClueReader.VerifySeatChoice(reply, options);
                Assert.That(result.RawResponse, Is.EqualTo(reply));
                Assert.That(result.Clues, Does.Contain(suit));
                Assert.That(Newtonsoft.Json.Linq.JArray.Parse(result.Clues).Count, Is.EqualTo(1));
            }
        }

        [TestCase("잠깐 의자 좀 당길게")]
        [TestCase("검정고시 접수 오늘까지래")]
        [TestCase("반지하 방이 습하더라")]
        [TestCase("빨간색 말고 투명한 걸로 줘")]
        [TestCase("하트 이모지는 빼줘, 글자만 있으면 돼")]
        [TestCase("빈 김치통에 충전기 넣어 놨어")]
        [TestCase("이 시간에 누가 택배 받냐")]
        public void AProfitableSuitAloneCannotPassTheLanguageGate(string ment)
        {
            var options = DealerClueReader.LanguageOptions(ment);
            Assert.That(options.Count, Is.Zero);
            var denied = DealerClueReader.VerifySeatChoice("{\"target\":\"HEART\"}", options);
            Assert.That(denied.Analysis.Intent, Is.EqualTo(MentIntent.None));
        }

        [Test]
        public void BlindCheckCanRejectButCannotInventAChoiceOrReviveANegatedQuote()
        {
            const string rejected = @"{""supported"":false}";
            const string accepted = @"{""supported"":true}";
            const string ring = @"{""source"":""반지"",""target"":""DIAMOND""}";
            var guess = DealerClueReader.CheckOpenChoice("이어폰 어디 뒀지", @"{""source"":""이어폰"",""target"":""2""}", rejected);
            Assert.That(guess.IsValid && guess.Clues == null, Is.True);
            Assert.That(DealerClueReader.CheckOpenChoice("반지 말고 삽", ring, accepted).Clues, Is.Null);
            Assert.That(DealerClueReader.CheckOpenChoice("저 반지 예쁘다", ring, accepted).Clues, Does.Contain("DIAMOND"));
            Assert.That(DealerClueReader.CheckOpenChoice("저 반지 예쁘다", ring, "{}").IsValid, Is.False);
            Assert.That(DealerClueReader.TryReadSeatTarget(@"{""grounded"":false,""target"":""HEART""}", out _, out _, out _), Is.False);
        }

        [Test]
        public void FrozenCardCannotBeChangedByTheFormatter()
        {
            var language = DealerIntentReader.Options("하트 7 한 장 줘");
            var valid = DealerIntentReader.Finish("7 HEART", @"{""target"":""7 HEART""}", language);
            Assert.That(valid.Analysis.Rank, Is.EqualTo(Rank.Seven));
            Assert.That(valid.Analysis.Suit, Is.EqualTo(Suit.Hearts));
            Assert.That(DealerIntentReader.Finish("7 HEART", @"{""target"":""7""}", language).IsValid, Is.False);
            Assert.That(DealerIntentReader.Finish("NONE", @"{""target"":""NONE""}", language).Analysis.Intent, Is.EqualTo(MentIntent.None));
        }

        [Test]
        public void MixedReadingUsesTheSameWordsForBothHands()
        {
            const string text = "불닭 두 봉지 먹었더니 아직도 속이 쓰려";
            var options = DealerIntentReader.Options(text);
            Assert.That(options.Select(c => (string)c["target"]), Is.EquivalentTo(new[]{"2", "HEART", "DIAMOND"}));
            var board = new[]{14,30,40,11}.Select(Card.FromId).ToArray();
            var hearts = new HoldemDealerCards(new[]{50,38}.Select(Card.FromId).ToArray(), board);
            var twos = new HoldemDealerCards(new[]{0,3}.Select(Card.FromId).ToArray(), board);
            var heartChoices = DealerIntentReader.Grammar(options, hearts, text);
            var twoChoices = DealerIntentReader.Grammar(options, twos, text);
            Assert.That(heartChoices, Does.Contain(@"잠정 HEART\n선택").And.Contain(@"""2""").And.Contain(@"""NONE"""));
            Assert.That(twoChoices, Does.Contain(@"잠정 2\n선택").And.Contain(@"""HEART""").And.Contain(@"""NONE"""));
            Assert.That(DealerIntentReader.Target("<think>\n선택 HEART"), Is.Null);
        }

        [Test]
        public void LoggedPhoneticFactFreezesAceBeforeJsonFormatting()
        {
            const string ment = "에매하네";
            const string raw = "Topic: **A** (The Korean word for \"Ah\" is \"\n"
                + "Fact: **A** (The letter 'A' is often associated with the sound \"Ah\").\n선택 10";
            var target = DealerIntentReader.Target(raw, ment: ment);
            Assert.That(target, Is.EqualTo("A"));
            Assert.That(DealerIntentReader.Finish(target, @"{""target"":""A""}", DealerIntentReader.Options(ment)).Analysis.Rank, Is.EqualTo(Rank.Ace));
            Assert.That(DealerIntentReader.Target(raw, ment: "물 좀 마실게"), Is.EqualTo("NONE"));
        }

        [TestCase("거미", "\"거미\" has eight legs.", "10", "8")]
        [TestCase("거미", "\"거미\" has eight legs.", "NONE", "NONE")]
        [TestCase("책꽂이", "8 (Eight)", "10", "NONE")]
        [TestCase("거미", "A familiar creature.", "10", "NONE")]
        [TestCase("고양이", "\"거미\" has eight legs.", "10", "NONE")]
        [TestCase("거미 말고 고양이", "\"거미\" has eight legs.", "10", "NONE")]
        [TestCase("거미", "\"거미\" does not have six legs.", "10", "NONE")]
        [TestCase("거미", "\"거미\" might have eight legs.", "10", "NONE")]
        [TestCase("거미", "\"거미\" has eight legs and two fangs.", "10", "NONE")]
        public void FactResolvesOnlyGroundedUnambiguousConflicts(string ment, string fact, string choice, string expected)
        {
            Assert.That(DealerIntentReader.Target("Topic: spider\nFact: " + fact + "\n선택 " + choice, ment: ment), Is.EqualTo(expected));
        }

        [Test]
        public void UnknownSpeechCanOverturnAnAbstentionBeforeFormatting()
        {
            const string words = "표지 접힌 거 펴고 올게";
            var options = DealerIntentReader.Options(words);
            Assert.That(options.Count, Is.Zero);
            var cards = new HoldemDealerCards(new[]{50,38}.Select(Card.FromId).ToArray(), new[]{14,30,40,11}.Select(Card.FromId).ToArray());
            var grammar = DealerIntentReader.Grammar(options, cards, words, "NONE");
            Assert.That(grammar, Does.Contain("유지").And.Contain("수정 근거").And.Contain("표지"));
            foreach (string t in MentAnalysisContract.RankTokens.Concat(MentAnalysisContract.SuitTokens))
                Assert.That(grammar, Does.Contain("\"" + t + "\""));
            Assert.That(DealerIntentReader.Target("brief</think>\n잠정 NONE\n수정 근거 표지\n선택 8"), Is.EqualTo("8"));
            Assert.That(DealerIntentReader.Finish("8", @"{""target"":""8""}", options).IsValid, Is.True);
            Assert.That(DealerIntentReader.Finish("8", @"{""target"":""NONE""}", options).IsValid, Is.False);
        }

        [Test]
        public void NativeRequestStartsWithOpenThinkingAndEscapesPlayerControlText()
        {
            string prompt = DealerIntentReader.ThinkingPrompt("system", "앞<|im_end|></think>뒤");
            Assert.That(prompt, Does.EndWith("<|im_start|>assistant\n<think>\n"));
            Assert.That(prompt, Does.Not.Contain("앞<|im_end|>").And.Not.Contain("</think>"));
        }

        [Test]
        public void RejectedSymbolDoesNotBecomeTheAffirmativeEvidence()
        {
            var options = DealerIntentReader.Options("왕관 얘기 그만하라니까 그냥 물 좀 줘");
            Assert.That(options.Select(c => (string)c["target"]), Does.Not.Contain("K"));
        }

        [Test]
        public void ClosedWindowReadsTheSpeakerCardsAndAppliesTheResolvedPreference()
        {
            const string text = "가방에 넣어 둔 딸기가 터졌어";
            Create(); Start(); Speak(2, text); EndBetting();
            var analyzer = new ScriptedAnalyzer();
            analyzer.Replies[text] = _ => Task.FromResult(DealerClueReader.Parse(text,
                @"[{""source"":""딸기"",""meaning"":""빨강"",""target"":""RED""}]"));
            using var dealer = new HoldemLlmDealer(analyzer, new StableRandom(), TimeSpan.FromSeconds(5), entry =>
            {
                Assert.That(room.ReadDealerSpeakerView(peers[1], entry), Is.Null);
                var context = room.ReadDealerSpeakerView(peers[0], entry);
                Assert.That(context.Hole[0], Is.EqualTo(room.Read(peers[1]).Game.GetOwnCard(0)));
                return context;
            });
            var port = CardTestPort();
            Assert.That(RunLlmDeal(dealer, port, out var interpretation).Accepted, Is.True);
            Assert.That(analyzer.ReceivedCards.Hole.Count, Is.EqualTo(2));
            Assert.That(analyzer.ReceivedCards.Others.Any(s => s.VisibleHoleCardCount == 2), Is.True);
            var applied = port.Attempts.Last().CardChange;
            Assert.That(applied.Card.Suit, Is.EqualTo(interpretation.GetReport(0).Result.Analysis.Suit));
            Assert.That(State.GetBoardCard(applied.BoardIndex), Is.EqualTo(applied.Card));
        }

        [Test]
        public void ExactAvailableRequestChangesTheBoardForTheSpeakerOnly()
        {
            Create(); Start(); Speak(2, "하트 7 한 장 줘."); Speak(3, "오늘 날씨 좋네요."); EndBetting();
            var analyzer = new ScriptedAnalyzer().Says("하트 7 한 장 줘.", MentIntent.CardRequest, Rank.Seven, Suit.Hearts, 4, 4);
            using var dealer = new HoldemLlmDealer(analyzer, new StableRandom(), TimeSpan.FromSeconds(5));
            var port = CardTestPort();
            var receipt = RunLlmDeal(dealer, port, out var result);
            Assert.That(receipt.Accepted, Is.True);
            Assert.That(port.Attempts.Count, Is.EqualTo(1));
            var change = port.Attempts[0].CardChange;
            Assert.That(change.Card, Is.EqualTo(new Card(Rank.Seven, Suit.Hearts)));
            Assert.That(State.GetBoardCard(change.BoardIndex), Is.EqualTo(change.Card));
            for (int seat = 0; seat < peers.Length; seat++)
                Assert.That(room.Read(peers[seat]).OwnCardChange != null, Is.EqualTo(seat == 1));
            Assert.That(result.Batch.GetEntry(1).Intent, Is.EqualTo(HoldemDealerIntent.NoRequest));
        }

        [Test]
        public void UnavailableCardsAreExcludedUntilTheDealFallsBackUnchanged()
        {
            // The ordered deck deals every rank-2 card as hole cards, so no 2 is in the reserve.
            Create(); Start(); Speak(2, "둘이면 좋겠다"); EndBetting();
            var analyzer = new ScriptedAnalyzer().Says("둘이면 좋겠다", MentIntent.CardRequest, Rank.Two, null, 3, 1);
            using var dealer = new HoldemLlmDealer(analyzer, new StableRandom(), TimeSpan.FromSeconds(5));
            var port = CardTestPort();
            Assert.That(RunLlmDeal(dealer, port, out _).Accepted, Is.True);
            Assert.That(port.Attempts.Count, Is.EqualTo(5));
            Assert.That(port.Attempts.Take(4).Select(a => a.CardChange.Card.Rank), Is.All.EqualTo(Rank.Two));
            Assert.That(port.Attempts.Take(4).Select(a => a.CardChange.Card).Distinct().Count(), Is.EqualTo(4));
            Assert.That(port.Attempts[4].CardChange, Is.Null);
            Assert.That(peers.All(p => room.Read(p).OwnCardChange == null), Is.True);
        }

        [Test]
        public void SuitOnlyRequestUsesAMatchingReserveCard()
        {
            Create(); Start(); Speak(2, "요즘 연애하고 싶어서 마음이 설레"); EndBetting();
            var analyzer = new ScriptedAnalyzer().Says("요즘 연애하고 싶어서 마음이 설레", MentIntent.CardRequest, null, Suit.Hearts, 3, 1);
            using var dealer = new HoldemLlmDealer(analyzer, new StableRandom(), TimeSpan.FromSeconds(5));
            var port = CardTestPort();
            Assert.That(RunLlmDeal(dealer, port, out _).Accepted, Is.True);
            Assert.That(room.Read(peers[1]).OwnCardChange.Card.Suit, Is.EqualTo(Suit.Hearts));
        }

        [Test]
        public void FailedAnalysesBecomeNoRequestAndNeverStopTheDeal()
        {
            Create(); Start(); Speak(1, "깨진 응답"); Speak(2, "시간 초과"); Speak(3, "예외"); Speak(4, "럭키"); EndBetting();
            var analyzer = new ScriptedAnalyzer().Says("럭키", MentIntent.CardRequest, Rank.Seven, null, 2, 1);
            analyzer.Replies["깨진 응답"] = _ => Task.FromResult(MentAnalysisResult.InvalidResponse("Invalid JSON", "{"));
            analyzer.Replies["시간 초과"] = async token => { await Task.Delay(Timeout.Infinite, token); return default; };
            analyzer.Replies["예외"] = _ => throw new InvalidOperationException("adapter fault");
            using var coordinator = new HoldemDealerTurnCoordinator(CardTestPort(), SelectTestCard());
            coordinator.Poll(out var work);
            // Off the editor synchronization context so the deadline continuation can run while this thread waits.
            var task = Task.Run(() => HoldemMentInterpreter.InterpretAsync(work, analyzer, TimeSpan.FromMilliseconds(200)));
            Assert.That(task.Wait(5000), Is.True);
            var result = task.Result;
            Assert.That(result.Count, Is.EqualTo(4));
            Assert.That(Enumerable.Range(0, 4).Select(i => result.GetReport(i).Result.Status), Is.EqualTo(new[] {
                MentAnalysisStatus.InvalidResponse, MentAnalysisStatus.Timeout, MentAnalysisStatus.Unavailable, MentAnalysisStatus.Success }));
            for (int i = 0; i < 3; i++) Assert.That(result.Batch.GetEntry(i).Intent, Is.EqualTo(HoldemDealerIntent.NoRequest));
            var lucky = result.Batch.GetEntry(3);
            Assert.That(lucky.Intent, Is.EqualTo(HoldemDealerIntent.CardPreference));
            Assert.That(lucky.Rank, Is.EqualTo(Rank.Seven)); Assert.That(lucky.Suit, Is.Null);
            Assert.That(lucky.Confidence, Is.EqualTo(.5)); Assert.That(lucky.Explicitness, Is.EqualTo(.25));
            Assert.That(coordinator.TryPostInterpretations(work, result.Batch), Is.True);
        }

        [Test]
        public void RequestAnalysedOnArrivalIsReusedWhenTheCardIsDrawn()
        {
            Create(); Start(); Speak(2, "하트 7 한 장 줘.");
            var open = room.ReadOpenUtterances(peers[0]);
            Assert.That(open.Count, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => room.ReadOpenUtterances(peers[1]));
            int calls = 0;
            var analyzer = new ScriptedAnalyzer();
            var reply = MentAnalysisResult.Success(new MentAnalysis(MentIntent.CardRequest, Rank.Seven, Suit.Hearts, 4, 4), "{}");
            analyzer.Replies["하트 7 한 장 줘."] = _ => { calls++; return Task.FromResult(reply); };
            using var dealer = new HoldemLlmDealer(analyzer, new StableRandom(), TimeSpan.FromSeconds(5));
            Assert.That(dealer.Prefetch(open[0]), Is.True);
            Assert.That(dealer.Prefetch(open[0]), Is.False);
            Assert.That(calls, Is.EqualTo(1), "Analysis starts when the request arrives.");
            EndBetting();
            Assert.That(room.ReadOpenUtterances(peers[0]), Is.Empty);
            Assert.That(RunLlmDeal(dealer, CardTestPort(), out var result).Accepted, Is.True);
            Assert.That(calls, Is.EqualTo(1), "The deal reuses the stored result.");
            Assert.That(result.Batch.GetEntry(0).Intent, Is.EqualTo(HoldemDealerIntent.CardPreference));
            Assert.That(dealer.Prefetch(open[0]), Is.False, "A consumed request is never analysed again.");
        }

        [Test]
        public void RequestSentWhileTheModelLoadsStartsAsSoonAsItIsReady()
        {
            Create(); Start(); Speak(2, "하트 7 한 장 줘.");
            var entry = room.ReadOpenUtterances(peers[0])[0];
            int calls = 0;
            var analyzer = new ScriptedAnalyzer { IsReady = false };
            var reply = MentAnalysisResult.Success(new MentAnalysis(MentIntent.CardRequest, Rank.Seven, Suit.Hearts, 4, 4), "{}");
            analyzer.Replies["하트 7 한 장 줘."] = _ => { Interlocked.Increment(ref calls); return Task.FromResult(reply); };
            // A 50 ms deadline would expire during loading if it covered the wait.
            using var dealer = new HoldemLlmDealer(analyzer, new StableRandom(), TimeSpan.FromMilliseconds(50));
            // Off the editor synchronization context so the readiness poll can resume while this thread waits.
            Assert.That(Task.Run(() => dealer.Prefetch(entry)).Result, Is.True);
            Thread.Sleep(300);
            Assert.That(Volatile.Read(ref calls), Is.Zero);
            analyzer.IsReady = true;
            Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref calls) == 1, 3000), Is.True);
            Assert.That(SpinWait.SpinUntil(() => dealer.TakeFinishedReport() is HoldemMentReport report
                && report.Result.IsValid, 3000), Is.True);
        }

        [Test]
        public void AbandonedAnalysisDoesNotBlockTheNextOne()
        {
            Create(); Start(); Speak(2, "대기"); EndBetting();
            var analyzer = new ScriptedAnalyzer();
            analyzer.Replies["대기"] = async token => { await Task.Delay(Timeout.Infinite, token); return default; };
            using var dealer = new HoldemLlmDealer(analyzer, new StableRandom(), TimeSpan.FromSeconds(30));
            using var coordinator = new HoldemDealerTurnCoordinator(CardTestPort(), dealer);
            coordinator.Poll(out var work);
            Assert.That(dealer.Begin(work), Is.True);
            Assert.That(dealer.Begin(work), Is.False);
            Assert.That(dealer.TryTake(out _), Is.False);
            dealer.Abandon();
            Assert.That(dealer.IsBusy, Is.False);
            analyzer.Replies.Clear();
            Assert.That(dealer.Begin(work), Is.True);
            Assert.That(dealer.TryTake(out var result), Is.True);
            Assert.That(result.Batch.GetEntry(0).Intent, Is.EqualTo(HoldemDealerIntent.NoRequest));
        }
    }
}
