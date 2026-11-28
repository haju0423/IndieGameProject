using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Poker.Llm
{
    // Internal hypotheses only. The final five-field analysis contract is unchanged.
    public static class MentCandidateNotes
    {
        public const int MinGenerationTokens = 192;
        public const int MaxCandidates = 3;
        private static readonly string[] Bases = { "LITERAL", "NUMBER_WORD", "COUNT", "SYMBOL", "COLOR", "PHRASE" };
        public static readonly string JsonSchema = BuildSchema();

        public static string Prepare(string ment, string reply)
        {
            if (string.IsNullOrWhiteSpace(ment) || string.IsNullOrWhiteSpace(reply)) return null;
            int thinkEnd = reply.LastIndexOf("</think>", StringComparison.Ordinal);
            if (thinkEnd >= 0) reply = reply.Substring(thinkEnd + "</think>".Length);
            else if (reply.Contains("<think>")) return null;

            JArray candidates;
            try { candidates = JArray.Parse(reply); }
            catch (JsonException) { return null; }
            if (candidates.Count > MaxCandidates) return null;

            var grounded = new JArray();
            foreach (var item in candidates)
            {
                if (!(item is JObject candidate) || candidate["source"]?.Type != JTokenType.String
                    || candidate["target"]?.Type != JTokenType.String || candidate["basis"]?.Type != JTokenType.String) continue;
                string source = (string)candidate["source"], target = (string)candidate["target"], basis = (string)candidate["basis"];
                if (string.IsNullOrWhiteSpace(source) || source.Length > 40 || ment.IndexOf(source, StringComparison.Ordinal) < 0
                    || Array.IndexOf(Bases, basis) < 0
                    || (Array.IndexOf(MentAnalysisContract.RankTokens, target) < 0 && Array.IndexOf(MentAnalysisContract.SuitTokens, target) < 0)) continue;
                bool isRank = Array.IndexOf(MentAnalysisContract.RankTokens, target) >= 0;
                if (((basis == "NUMBER_WORD" || basis == "COUNT") && !isRank) || (basis == "COLOR" && isRank)) continue;
                // Keep the hypotheses, but never pass generated link prose on as verified facts.
                grounded.Add(new JObject { ["source"] = source, ["target"] = target, ["basis"] = basis });
            }
            return grounded.Count == 0 ? null : grounded.ToString(Formatting.None);
        }

        private static string BuildSchema()
        {
            var targets = new JArray(MentAnalysisContract.RankTokens);
            foreach (string suit in MentAnalysisContract.SuitTokens) targets.Add(suit);
            return new JObject
            {
                ["type"] = "array", ["minItems"] = 0, ["maxItems"] = MaxCandidates,
                ["items"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["source"] = new JObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 40 },
                        ["basis"] = new JObject { ["type"] = "string", ["enum"] = new JArray(Bases) },
                        ["link"] = new JObject { ["type"] = "string", ["maxLength"] = 12 },
                        ["target"] = new JObject { ["type"] = "string", ["enum"] = targets }
                    },
                    ["required"] = new JArray("source", "basis", "link", "target"), ["additionalProperties"] = false
                }
            }.ToString(Formatting.None);
        }
    }
}
