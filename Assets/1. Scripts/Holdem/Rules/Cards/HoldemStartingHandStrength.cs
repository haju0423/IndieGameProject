namespace Poker.Foundation
{
    /// <summary>A preflop display rating for the player's first two cards.</summary>
    public static class HoldemStartingHandStrength
    {
        // Sklansky and Malmuth, Hold 'em Poker for Advanced Players, "Hand Rankings", pp. 14–15.
        // Groups 1 / 2 / 3–4 / 5–6 / 7–8 / ungrouped map to 5 / 4 / 3 / 2 / 1 / 0 stars.
        // Ranks descend from ace to two. Suited hands are above the diagonal.
        private static readonly byte[,] Rating =
        {
                // A  K  Q  J  T  9  8  7  6  5  4  3  2
            { 5, 5, 4, 4, 3, 2, 2, 2, 2, 2, 2, 2, 2 }, // A
            { 4, 5, 4, 3, 3, 2, 1, 1, 1, 1, 1, 1, 1 }, // K
            { 3, 3, 5, 3, 3, 2, 1, 0, 0, 0, 0, 0, 0 }, // Q
            { 3, 2, 2, 5, 3, 3, 2, 1, 0, 0, 0, 0, 0 }, // J
            { 2, 2, 2, 2, 4, 3, 2, 1, 0, 0, 0, 0, 0 }, // T
            { 1, 1, 1, 1, 1, 3, 3, 2, 1, 0, 0, 0, 0 }, // 9
            { 0, 0, 0, 1, 1, 1, 3, 2, 2, 1, 0, 0, 0 }, // 8
            { 0, 0, 0, 0, 0, 0, 1, 2, 2, 2, 1, 0, 0 }, // 7
            { 0, 0, 0, 0, 0, 0, 0, 1, 2, 2, 1, 0, 0 }, // 6
            { 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 2, 1, 0 }, // 5
            { 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1 }, // 4
            { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1 }, // 3
            { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1 }, // 2
        };

        public static int Stars(Card first, Card second)
        {
            int one = (int)Rank.Ace - (int)first.Rank;
            int two = (int)Rank.Ace - (int)second.Rank;
            int high = System.Math.Min(one, two);
            int low = System.Math.Max(one, two);
            return first.Suit == second.Suit ? Rating[high, low] : Rating[low, high];
        }
    }
}
