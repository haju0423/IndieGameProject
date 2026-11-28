using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Poker.Application;

namespace Poker.Llm
{
    // Text-only ridge scores. Only the live listener combines them with this seat's draws.
    public sealed class DealerTextPrior
    {
        private static readonly string[] Labels = MentAnalysisContract.RankTokens
            .Concat(MentAnalysisContract.SuitTokens).Append("NONE").ToArray();
        private readonly Dictionary<string, float[]> features = new Dictionary<string, float[]>();
        private readonly float[] intercept;

        public DealerTextPrior(Stream input)
        {
            using var reader = new BinaryReader(new GZipStream(input, CompressionMode.Decompress), Encoding.UTF8);
            string version = Encoding.ASCII.GetString(reader.ReadBytes(4));
            int count = reader.ReadInt32(), width = reader.ReadInt32();
            if (version != "DTP1" || width != Labels.Length || count < 1)
                throw new InvalidDataException("Incompatible dealer text prior.");
            intercept = ReadWeights(reader, width);
            for (int i = 0; i < count; i++)
            {
                string term = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));
                features.Add(term, ReadWeights(reader, width + 1));
            }
        }

        private static float[] ReadWeights(BinaryReader reader, int count)
        {
            var weights = new float[count];
            for (int i = 0; i < count; i++) weights[i] = reader.ReadSingle();
            return weights;
        }

        private float[] Scores(string text)
        {
            var terms = new HashSet<string>();
            var scores = new float[Labels.Length];
            double norm = 0;
            foreach (Match word in Regex.Matches(text.ToLowerInvariant(), @"[가-힣a-z0-9]+"))
            {
                string bounded = "^" + word.Value + "$";
                for (int i = 0; i < bounded.Length; i++)
                    for (int n = 2; n <= 5 && i + n <= bounded.Length; n++)
                    {
                        string term = bounded.Substring(i, n);
                        if (!terms.Add(term) || !features.TryGetValue(term, out var w)) continue;
                        norm += w[0] * w[0];
                        for (int j = 0; j < scores.Length; j++) scores[j] += w[0] * w[j + 1];
                    }
            }
            float length = (float)Math.Max(.01, Math.Sqrt(norm));
            for (int j = 0; j < scores.Length; j++) scores[j] = intercept[j] + scores[j] / length;
            return scores;
        }

        public string Propose(string ment, HoldemDealerCards cards, JArray options, out double margin, out string candidateNotes)
        {
            string source = DealerClueReader.AffirmativeText(ment);
            var scores = Scores(source);
            var draws = DealerClueReader.Draws(cards);
            var knownCards = cards.Hole.Concat(cards.Board).Concat(cards.Others.SelectMany(seat =>
                Enumerable.Range(0, seat.VisibleHoleCardCount).Select(seat.GetVisibleHoleCard)));
            var exhaustedRanks = new HashSet<string>(knownCards.Distinct().GroupBy(card => card.Rank)
                .Where(group => group.Count() == 4).Select(group => MentAnalysisContract.RankToToken(group.Key)));
            var ranked = new Dictionary<string,double>();
            for (int i = 0; i < Labels.Length - 1; i++)
            {
                string t = Labels[i];
                string mate = t switch { "HEART" => "DIAMOND", "DIAMOND" => "HEART", "CLUB" => "SPADE", "SPADE" => "CLUB", _ => null };
                double evidence = scores[i];
                if (mate != null) evidence = Math.Max(evidence, scores[Array.IndexOf(Labels, mate)] - .14);
                var clues = options.Where(o => (string)o["target"] == t).ToArray();
                if (clues.Length != 0) evidence += clues.Any(o => (string)o["basis"] != "DEFINITION") ? .55 : .25;
                double textFloor = mate == null ? .14 : .20;
                if (evidence < (clues.Length == 0 ? textFloor : .09)) continue;
                bool clearReading = clues.Any(o => (string)o["basis"] == "LITERAL")
                    || (scores[i] > .50 && scores[Labels.Length - 1] < .30);
                double tableWeight = draws.TryGetValue(t, out var category) ? .03 * (int)category + .06
                    : clearReading ? -.10 : -.45;
                // A player can clearly signal a blocked rank. The resolver owns availability.
                if (clues.Length > 0 && exhaustedRanks.Contains(t)) tableWeight = 0;
                ranked[t] = evidence + tableWeight;
            }
            ranked["NONE"] = Math.Max(.24, scores[Labels.Length - 1] + .15);
            if (source != ment && options.Count == 0) ranked["NONE"] += .20;
            var top = ranked.OrderByDescending(kv => kv.Value).Take(2).ToArray();
            margin = top.Length == 1 ? .5 : top[0].Value - top[1].Value;
            string Describe(string token)
            {
                var sourceWords = options.Where(o => (string)o["target"] == token).Select(o => (string)o["source"]).Distinct();
                string draw = draws.TryGetValue(token, out var hand) ? hand.ToString()
                    : exhaustedRanks.Contains(token) ? "네 장 모두 사용됨" : "—";
                return FormattableString.Invariant($"{token} {ranked[token]:0.00} (문장 {scores[Array.IndexOf(Labels, token)]:0.00}, 단서 {string.Join("/", sourceWords)}, 족보 {draw})");
            }
            candidateNotes = string.Join(" / ", top.Select(p => Describe(p.Key)));
            // Both meanings already cleared the text evidence floor. Use the hand only to
            // resolve a close contest between cards after the abstention check.
            if (top.Length == 2 && margin <= .15 && top[0].Key != "NONE" && top[1].Key != "NONE"
                && !draws.ContainsKey(top[0].Key) && draws.ContainsKey(top[1].Key)
                && (scores[Array.IndexOf(Labels, top[1].Key)] >= .20 || options.Any(o => (string)o["target"] == top[1].Key))
                && !options.Any(o => (string)o["target"] == top[0].Key && (string)o["basis"] == "LITERAL"))
            {
                candidateNotes += "\n손패 경합 " + top[1].Key + " → " + draws[top[1].Key];
                return top[1].Key;
            }
            return top[0].Key;
        }
    }
}
