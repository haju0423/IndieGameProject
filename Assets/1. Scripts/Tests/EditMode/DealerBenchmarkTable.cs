using System;
using System.Collections.Generic;
using System.Linq;
using Poker.Application;
using Poker.Online;

namespace Poker.Foundation.Tests
{
    // A real four-seat session with the fixture's private cards and already visible board.
    // Opponents, burns and reserve are sampled before the analyzer receives its input.
    public sealed class DealerBenchmarkTable
    {
        private readonly SeatId player = new SeatId(1);
        private readonly HoldemSession session;
        public HoldemDealerCards Cards { get; }
        public List<Card> Rejected { get; } = new List<Card>();
        public Card Revealed { get; private set; }
        public Card? Applied { get; private set; }

        private sealed class FixtureShuffle : IRandomSource
        {
            private readonly Queue<int> choices = new Queue<int>();
            public FixtureShuffle(Card[] hole, Card[] board, int seed, Card[] opponents)
            {
                var rng = new Random(seed);
                var taken = new HashSet<Card>(hole.Concat(board));
                if (hole.Length != 2 || board.Length < 3 || board.Length > 4 || taken.Count != hole.Length + board.Length)
                    throw new ArgumentException("Expected two hole cards and a three- or four-card board.");
                if (opponents != null && (opponents.Length != 6 || opponents.Any(card => !taken.Add(card))))
                    throw new ArgumentException("Expected six distinct opponent cards outside the hand and board.");
                var remaining = Enumerable.Range(0, 52).Select(Card.FromId).Where(c => !taken.Contains(c)).ToArray();
                for (int i = remaining.Length - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (remaining[i], remaining[j]) = (remaining[j], remaining[i]);
                }
                var order = new Card?[52];
                order[3] = hole[0]; order[7] = hole[1];
                if (opponents != null)
                    for (int seat = 0; seat < 3; seat++)
                    {
                        order[seat] = opponents[2 * seat];
                        order[4 + seat] = opponents[2 * seat + 1];
                    }
                int[] positions = { 9, 10, 11, 13 };
                for (int i = 0; i < board.Length; i++) order[positions[i]] = board[i];
                int k = 0;
                for (int i = 0; i < order.Length; i++) if (!order[i].HasValue) order[i] = remaining[k++];
                var deck = Enumerable.Range(0, 52).Select(Card.FromId).ToArray();
                for (int i = 51; i > 0; i--)
                {
                    int j = Array.IndexOf(deck, order[i].Value);
                    choices.Enqueue(j);
                    (deck[i], deck[j]) = (deck[j], deck[i]);
                }
                choices.Enqueue(3); // Flop, turn, river (3/1/1).
            }
            public int NextInt(int max) => choices.Dequeue();
        }

        public DealerBenchmarkTable(Card[] hole, Card[] board, int seed, Card[] opponents = null)
        {
            var seats = Enumerable.Range(1, 4).Select(i => new SeatId(i)).ToArray();
            session = new HoldemSession(Guid.NewGuid(), HoldemLlmTableDealer.CreateConfig(), seats, player,
                new FixtureShuffle(hole, board, seed, opponents));
            Check(session.StartNextHand(Guid.NewGuid(), Guid.NewGuid(), 0));
            var view = session.GetSnapshot(player);
            while (view.BoardCount < board.Length)
            {
                CloseBets();
                Check(Deal(null));
                view = session.GetSnapshot(player);
                Check(session.ResumeAfterReveal(new HoldemRevealCommand(session.SessionId, view.HandId,
                    Guid.NewGuid(), session.Version, view.Street)));
            }
            view = session.GetSnapshot(player);
            if (!hole.SequenceEqual(Enumerable.Range(0, 2).Select(view.GetOwnCard)) ||
                !board.SequenceEqual(Enumerable.Range(0, view.BoardCount).Select(view.GetBoardCard)))
                throw new InvalidOperationException("Session dealt a different fixture.");
            Cards = new HoldemDealerCards(hole, board, seats.Skip(1).Select(s => session.GetSnapshot(s).GetSeat(s)).ToArray());
        }

        private static void Check(HoldemReceipt receipt)
        {
            if (!receipt.Accepted) throw new InvalidOperationException("Benchmark session rejected " + receipt.Error);
        }

        private void CloseBets()
        {
            while (session.PendingDeal == null)
            {
                var actor = session.GetSnapshot(player).CurrentSeat.Value;
                var view = session.GetSnapshot(actor);
                Check(session.Submit(actor, HoldemCommand.Act(session.SessionId, view.HandId, Guid.NewGuid(), actor,
                    session.Version, view.LegalActions.CanCheck ? BettingAction.Check() : BettingAction.Call())));
            }
        }

        private HoldemReceipt Deal(HoldemCardChange change)
        {
            var d = session.PendingDeal;
            return session.ApplyDealerDeal(new HoldemDealCommand(d.SessionId, d.HandId, d.WindowId, Guid.NewGuid(),
                session.Version, d.Street, change));
        }

        public void Apply(HoldemDealerInterpretation intent, IRandomSource random)
        {
            CloseBets();
            var window = session.PendingDeal;
            var resolver = new HoldemRequestedCardResolver(random);
            int index = window.BoardStart;
            while (true)
            {
                var selection = resolver.ResolveWindow(window, intent);
                if (selection.Kind == HoldemDealerSelectionKind.Unchanged) break;
                index = selection.BoardIndex;
                var receipt = Deal(new HoldemCardChange(window.WindowId, selection.UtteranceId, player, index,
                    selection.Card, selection.SourceScope));
                if (receipt.Accepted) { Applied = selection.Card; break; }
                if (receipt.Error != HoldemCommandError.InvalidCardChange) Check(receipt);
                if (!resolver.RejectProposal(window.WindowId)) throw new InvalidOperationException("Lost rejected proposal.");
                Rejected.Add(selection.Card);
            }
            if (!Applied.HasValue) Check(Deal(null));
            Revealed = session.GetSnapshot(player).GetBoardCard(index);
            if (Applied.HasValue && Applied != Revealed) throw new InvalidOperationException("Committed board differs from request.");
        }
    }
}
