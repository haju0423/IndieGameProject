using System.Linq;
using NUnit.Framework;
using Poker.Application;

namespace Poker.Foundation.Tests
{
    public sealed class DealerBenchmarkDrawTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void CommitsThePreferenceOrRevealsNormallyWhenTheReserveHasNoMatch(bool unavailable)
        {
            var hole = unavailable ? new[]{ new Card(Rank.Ace, Suit.Spades), new Card(Rank.Ace, Suit.Hearts) }
                : new[]{ new Card(Rank.Two, Suit.Hearts), new Card(Rank.Seven, Suit.Hearts) };
            var board = unavailable ? new[]{ new Card(Rank.Ace, Suit.Clubs), new Card(Rank.Ace, Suit.Diamonds), new Card(Rank.Five, Suit.Spades) }
                : new[]{ new Card(Rank.King, Suit.Hearts), new Card(Rank.Ace, Suit.Hearts), new Card(Rank.Queen, Suit.Spades) };
            var table = new DealerBenchmarkTable(hole, board, 541);
            var intent = new HoldemDealerInterpretation(System.Guid.NewGuid(), HoldemDealerIntent.CardPreference,
                unavailable ? Rank.Ace : (Rank?)null, unavailable ? (Suit?)null : Suit.Hearts, .75, .75);
            using var random = new CryptographicRandomSource();
            table.Apply(intent, random);
            Assert.That(table.Cards.Others.Count, Is.EqualTo(3));
            Assert.That(table.Cards.Others.All(s => s.VisibleHoleCardCount == 2), Is.True);
            Assert.That(hole.Concat(board).Contains(table.Revealed), Is.False);
            if (unavailable)
            {
                Assert.That(table.Applied.HasValue, Is.False);
                Assert.That(table.Rejected.Count, Is.EqualTo(4));
                Assert.That(table.Rejected.Distinct().Count(), Is.EqualTo(4));
            }
            else
            {
                Assert.That(table.Applied, Is.EqualTo(table.Revealed));
                Assert.That(table.Revealed.Suit, Is.EqualTo(Suit.Hearts));
            }
        }
    }
}
