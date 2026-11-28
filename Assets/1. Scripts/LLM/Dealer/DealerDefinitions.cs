using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Poker.Application;

namespace Poker.Llm
{
    // NIKL definitions supply ordinary meanings of words. Only the model can select a card.
    public sealed class DealerDefinitions
    {
        private readonly Dictionary<string, List<string[]>> entries = new Dictionary<string, List<string[]>>();
        private static readonly Regex Ending = new Regex(@"^(?:들)?(?:으로|에서|까지|부터|처럼|한테|보다|이라|이라서|라고|이랑|하고|밖에|마다|마저|조차|인데|인데도|였|이었|이라던|[은는이가을를에와과로도만랑인임])(?:[가-힣]{0,3})$");

        public DealerDefinitions(Stream compressed)
        {
            using var zip = new GZipStream(compressed, CompressionMode.Decompress);
            using var reader = new StreamReader(zip);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var fields = line.Split('\t');
                if (fields.Length != 5) continue;
                if (!entries.TryGetValue(fields[0], out var senses))
                    entries.Add(fields[0], senses = new List<string[]>());
                senses.Add(fields);
            }
        }

        // A particle can follow an entire headword. A syllable embedded in an unrelated
        // lexical compound is not the same headword.
        private IEnumerable<string[]> Senses(string statement)
        {
            var used = new HashSet<string>();
            foreach (Match m in Regex.Matches(DealerClueReader.AffirmativeText(statement), @"[가-힣]{2,}"))
            {
                for (int n = Math.Min(m.Length, 16); n >= 2; n--)
                {
                    var word = m.Value.Substring(0, n);
                    if (!entries.TryGetValue(word, out var senses)) continue;
                    if (n != m.Length && !Ending.IsMatch(m.Value.Substring(n))) continue;
                    if (used.Add(word))
                        foreach (var sense in senses.Take(5)) yield return sense;
                    break;
                }
            }
        }

        public string Include(string statement, HoldemDealerCards cards, JArray language)
        {
            var draws = DealerClueReader.Draws(cards);
            var references = new List<string>();
            foreach (var sense in Senses(statement))
            {
                references.Add(sense[0] + " = " + sense[1] + " (" + sense[2] + ")");
                foreach (var feature in sense[4].Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries))
                {
                    var targets = feature == "RED" ? new[]{"HEART","DIAMOND"} :
                                  feature == "BLACK" ? new[]{"CLUB","SPADE"} : new[]{feature};
                    foreach (var t in targets)
                    {
                        if (!draws.ContainsKey(t) || language.Any(x => (string)x["source"] == sense[0] && (string)x["target"] == t)) continue;
                        language.Add(new JObject { ["source"] = sense[0], ["target"] = t, ["basis"] = "DEFINITION", ["meaning"] = sense[2] });
                    }
                }
            }
            return string.Join("\n", references.Take(14));
        }
    }
}
