using System;
using System.Collections.Generic;
using Poker.Foundation;

namespace Poker.Application
{
    /// <summary>
    /// Host-only: turns a selected partial or exact preference into one concrete community change.
    /// The host cannot read deck order, so matching cards are proposed in random order; a card the
    /// core rejects is excluded for that deal window. With no candidates left the deal is unchanged.
    /// The slot within the next reveal is drawn at random.
    /// </summary>
    public sealed class HoldemRequestedCardResolver
    {
        private readonly IRandomSource random;
        private readonly HashSet<Card> rejected = new HashSet<Card>();
        private Guid window, utterance;
        private Card? proposed;

        public HoldemRequestedCardResolver(IRandomSource random)
        { this.random = random ?? throw new ArgumentNullException(nameof(random)); }

        public HoldemDealerSelection Resolve(HoldemDealerWork work, HoldemDealerInterpretation selected)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));
            return ResolveWindow(work.TargetDeal, selected);
        }

        public HoldemDealerSelection ResolveWindow(HoldemDealWindow deal, HoldemDealerInterpretation selected)
        {
            if (deal == null) throw new ArgumentNullException(nameof(deal));
            if (selected == null) throw new ArgumentNullException(nameof(selected));
            if (selected.Intent != HoldemDealerIntent.CardPreference) return HoldemDealerSelection.Unchanged();
            if (deal.WindowId != window || selected.UtteranceId != utterance)
            { rejected.Clear(); window = deal.WindowId; utterance = selected.UtteranceId; }

            Card? match = DrawMatchingCard(selected, rejected, random);
            if (!match.HasValue) { proposed = null; return HoldemDealerSelection.Unchanged(); }
            var chosen = match.Value;
            int slot = deal.BoardStart + random.NextInt(deal.CardCount);
            proposed = chosen;
            return HoldemDealerSelection.Change(selected.UtteranceId, slot, chosen,
                HoldemCardSourceScope.UndealtOutsideCurrentHandRunout);
        }

        public static Card? DrawMatchingCard(HoldemDealerInterpretation selected, ISet<Card> excluded, IRandomSource random)
        {
            var candidates = new List<Card>(13);
            for (int id = 0; id < Card.DeckSize; id++)
            {
                var card = Card.FromId(id);
                if (selected.Rank.HasValue && card.Rank != selected.Rank.Value) continue;
                if (selected.Suit.HasValue && card.Suit != selected.Suit.Value) continue;
                if (!excluded.Contains(card)) candidates.Add(card);
            }
            return candidates.Count == 0 ? (Card?)null : candidates[random.NextInt(candidates.Count)];
        }

        /// <summary>Call after the core definitively rejected the last proposed card. True if another proposal may follow.</summary>
        public bool RejectProposal(Guid dealWindowId)
        {
            if (!proposed.HasValue || dealWindowId != window) return false;
            rejected.Add(proposed.Value); proposed = null;
            return true;
        }
    }
}
