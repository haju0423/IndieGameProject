using System;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Poker.Application;

namespace Poker.Llm
{
    public static class DealerIntentReader
    {
        // Independent of the table. Multiple candidates can belong to the same word or sentence.
        private static readonly (string pattern, string meaning, string targets)[] Families =
        {
            (@"(?<![가-힣])(?:혼자|홀로|솔로|싱글|선두|맨앞|일등|첫째)|(?<![A-Za-z])A(?=형|조|반|급)", "하나·첫 번째", "A"),
            (@"더블|듀오|듀얼|쌍둥이|한\s*쌍|한쪽씩\s*나눠|양쪽\s*다", "둘", "2"),
            (@"트리플|트리오|해트트릭|삼각|삼세판", "셋", "3"),
            (@"(?<!스)쿼드|콰르텟|네컷|사각|만루\s*홈런", "넷", "4"),
            (@"펜타|퀸텟|오각|별점\s*만점|풋살.{0,12}(?:한\s*팀|인원|선수)", "다섯", "5"),
            (@"식스|헥사|육각|육면|(?<![가-힣])육회", "여섯·육 발음", "6"),
            (@"세븐|일주일|한\s*주|이번\s*주\s*내내|칠각", "일곱", "7"),
            (@"에이트|옥타|팔각|팔도", "여덟·팔 발음", "8"),
            (@"나인|구부\s*능선|구각", "아홉", "9"),
            (@"텐핀|십각|데카", "열", "10"),
            (@"잭|제이(?=팝|[A-Z])", "잭·제이 발음", "J"),
            (@"퀸|여왕|왕비", "퀸·여왕", "Q"),
            (@"(?<![가-힣])킹|(?:버거|라이온|드래곤)킹|[대국마]왕|왕(?=돈|관|좌|자님)", "킹·왕", "K"),
            (@"좋아요|설레|설렜|썸\s*(?:타|탄)|연애|사랑|애정|두근|심쿵|체력|생명력", "애정·생명의 하트 상징", "HEART"),
            (@"크리스[털탈]|루비|사파이어|에메랄드|수정\s*구슬|금강석", "보석", "DIAMOND"),
            (@"세잎풀|네잎|세잎|클로버|토끼풀", "풀잎 상징", "CLUB"),
            (@"행운|럭키|운\s*(?:몰아|좋)|운수\s*좋", "행운의 숫자·네잎클로버", "7 CLUB"),
            (@"발굴|굴착|포클레인|(?:화석|흙|땅)(?:부터|만|을|이나)?\s*파", "땅을 파는 도구", "SPADE"),
            (@"깜깜|캄캄|암전|암흑|먹물|까마귀|흑탄|석탄|아스팔트|다크\s*모드|검게|그을음", "검정", "SPADE CLUB"),
            (@"피맛|핏빛|선혈|출혈|홍당무|앵두|석류|고추장|비빔면|고춧물|떡볶이|토마토", "대표적인 빨강", "HEART DIAMOND")
        };
        private static readonly string[] NativeNumbers = {"한","두","세","네","다섯","여섯","일곱","여덟","아홉","열"};
        private static readonly Regex NativeCount = new Regex(
            @"(?<![가-힣A-Za-z0-9])(?<n>한|두|세|네|다섯|여섯|일곱|여덟|아홉|열)\s*(?:봉지|봉|팩|상자|그릇|묶음|잔|병|편|판|팀|곳|줄|송이|포기|표|발|명|사람|마리|쌍둥이|개|잎|박자|시간|걸음|살|장)(?=$|[\s,.!?]|인지|인데|였|[이가는은을를와과도만씩째의에])");
        private static readonly Regex CountedTerm = new Regex(
            @"(?<![가-힣A-Za-z0-9])(?<n>10|[1-9]|[일이삼사오육칠팔구십])(?:\s*(?:박자|중주|중창|인조|부작|등분|음절|학기|주년|강전|회전|연승|연패|점차|퍼센트|(?:층|년|퍼)(?=$|[\s,.!?]|부터|밖에|뿐|씩|쯤|까지|라도|나)|원짜리|번째)|(?:각형|각뿔|각기둥|면체|발이|방향|계절|대양|대륙))");

        public static JArray Options(string ment)
        {
            var options = DealerClueReader.LanguageOptions(ment);
            if (options.Any(c => (string)c["basis"] == "EXACT")) return options;
            var text = DealerClueReader.AffirmativeText(ment);
            var quantities = NativeCount.Matches(text).Cast<Match>().ToArray();
            foreach (var count in quantities)
            {
                int value = Array.IndexOf(NativeNumbers, count.Groups["n"].Value) + 1;
                options.Add(new JObject { ["source"] = count.Value, ["meaning"] = "수량", ["target"] = value == 1 ? "A" : value.ToString(), ["basis"] = "WORD" });
            }
            foreach (Match count in CountedTerm.Matches(text))
            {
                string n = count.Groups["n"].Value;
                int index = "일이삼사오육칠팔구십".IndexOf(n, StringComparison.Ordinal);
                var value = index < 0 ? n : (index + 1).ToString();
                options.Add(new JObject { ["source"] = count.Value, ["meaning"] = "수량", ["target"] = value == "1" ? "A" : value, ["basis"] = "WORD" });
            }
            foreach (var family in Families)
            {
                foreach (Match match in Regex.Matches(text, family.pattern))
                {
                    if (family.meaning.Contains("빨강") && Regex.IsMatch(text.Substring(0, match.Index), @"(?:하얀|흰색|백색|간장|들기름)\s*$")) continue;
                    string targets = family.targets;
                    // An explicit count governs the noun it modifies. Preserve independent
                    // nonnumeric readings of the same phrase (for example a shape or suit).
                    if (quantities.Any(q => q.Index <= match.Index && q.Index + q.Length >= match.Index + match.Length)
                        && Regex.IsMatch(targets, @"^(?:10|[2-9])$")) continue;
                    foreach (var target in targets.Split(' '))
                    {
                        if (options.Any(c => (string)c["source"] == match.Value && (string)c["target"] == target)) continue;
                        options.Add(new JObject { ["source"] = match.Value, ["meaning"] = family.meaning, ["target"] = target,
                            ["basis"] = family.meaning.Contains("빨강") || family.meaning == "검정" ? "COLOR" : "WORD" });
                    }
                }
            }
            return options;
        }

        public const string SystemPrompt = "요청자는 일상 멘트로 다음 공용 카드의 랭크나 무늬 하나를 암시했다. 요청자 손패와 보드를 보고 어떤 족보를 노리는지 파악하라. 원문에 있는 서로 다른 단서가 모두 자연스러우면 그 목표를 실제로 이루는 쪽을 택한다. 뚜렷한 단서 하나면 그대로 읽는다. 사물·색·인원수를 새로 꾸며내야 할 때는 보류한다.";
        public const string FormatPrompt = "첫 판정에서 확정한 토큰을 JSON의 target 필드로 복사한다.";

        private static string ExactTarget(JArray options)
        {
            if (!options.Any(c => (string)c["basis"] == "EXACT")) return null;
            var ts = options.Select(c => (string)c["target"]).ToArray();
            return ts.Single(MentAnalysisContract.RankTokens.Contains) + " " + ts.Single(MentAnalysisContract.SuitTokens.Contains);
        }

        // The order is a prior. Every language-supported choice and abstention stay reachable.
        private static string[] RankedTargets(JArray options, HoldemDealerCards cards)
        {
            string exact = ExactTarget(options);
            if (exact != null) return new[]{exact};
            var draws = DealerClueReader.Draws(cards);
            return options.Select(c => (string)c["target"]).Distinct()
                .OrderByDescending(t => options.Any(c => (string)c["target"] == t && (string)c["basis"] == "LITERAL"))
                .ThenByDescending(t => draws.TryGetValue(t, out var category) ? (int)category : -1).ToArray();
        }

        // A separate experiment supplies sentence-level scores. It never supplies the writer's target.
        public static string SuggestedTarget(JObject scores, JArray options, HoldemDealerCards cards)
        {
            var optionsByHand = RankedTargets(options, cards);
            if (scores == null) return optionsByHand.FirstOrDefault() ?? "NONE";
            if (ExactTarget(options) != null || options.Any(o => (string)o["basis"] == "LITERAL"))
                return optionsByHand[0];
            if ((double)scores["NONE"] >= 0.02) return "NONE";
            if (optionsByHand.Length > 0) return optionsByHand[0];
            var draws = DealerClueReader.Draws(cards);
            string paired(string t) => t == "HEART" ? "DIAMOND" : t == "DIAMOND" ? "HEART" :
                t == "SPADE" ? "CLUB" : t == "CLUB" ? "SPADE" : null;
            var sorted = draws.OrderByDescending(d => (int)d.Value)
                .ThenByDescending(d => cards.Hole.Any(c => MentAnalysisContract.RankToToken(c.Rank) == d.Key));
            var best = sorted.Select((d,i) => {
                double score = (double)scores[d.Key];
                var colourMate = paired(d.Key);
                if (colourMate != null) score = Math.Max(score, (double)scores[colourMate] - .055);
                return new { target = d.Key, score = score + (i == 0 ? .035 : 0) };
            }).OrderByDescending(c => c.score).FirstOrDefault();
            return best != null && best.score >= .14 ? best.target : "NONE";
        }

        public static string Message(string ment, HoldemDealerCards cards, JArray options)
        {
            string context = DealerClueReader.SeatMessage(ment, cards, options, false);
            if (options.Count == 0)
            {
                var goals = DealerClueReader.Draws(cards).OrderByDescending(p => p.Value).Select(p => p.Key);
                return context + "\n요청자에게 유리한 값(강한 족보순): " + string.Join(", ", goals)
                    + "\n친구가 이 말을 골라 보낸 이유를 찾아라. 문장을 되쓰지 말고 소재의 통상적인 수, 이름, 행동, 상징 중 무엇이 유리한 값과 통하는지 생각한다."
                    + " 거절·취소된 말은 제외한다. 특별한 단서 없이 아무 일상 대화에나 붙일 수 있는 설명이면 보류한다."
                    + " 생각을 마치고 판정을 쓴 다음 근거가 된 원문 어절을 고른다.\n현재 유효한 구절: " + JsonConvert.ToString(DealerClueReader.AffirmativeText(ment));
            }
            var prior = RankedTargets(options, cards)[0];
            return context + "\n손패와 멘트를 합친 잠정 해석은 " + prior + "이다. 다른 해석이 가능하다는 이유만으로 바꾸지 않는다. 원문에 더 강한 반대 근거가 있으면 수정하고 증거가 부족하면 보류한다. 최종 의도를 확정하라.";
        }

        private static string Literal(string text) => JsonConvert.ToString(text);

        public static string Grammar(JArray options, HoldemDealerCards cards, string ment)
        {
            var targets = RankedTargets(options, cards);
            string decision;
            if (targets.Length == 0)
            {
                var all = MentAnalysisContract.RankTokens.Concat(MentAnalysisContract.SuitTokens);
                var words = Regex.Matches(DealerClueReader.AffirmativeText(ment), @"[\p{L}\p{N}]+")
                    .Cast<Match>().Select(m => m.Value).Distinct().Select(Literal).ToArray();
                string conclusion = Literal("판정 NONE");
                if (words.Length > 0) conclusion += " | " + Literal("판정 ") + " (" + string.Join(" | ", all.Select(Literal))
                    + ") " + Literal("\n단서 ") + " (" + string.Join(" | ", words) + ")";
                return "root ::= [^<]{1,260} " + Literal("</think>") + " [ \\n]{0,2} (" + conclusion + ")";
            }
            else
            {
                var choices = targets.Concat(new[]{"NONE"}).Select(Literal);
                decision = Literal("잠정 " + targets[0] + "\n선택 ") + " (" + string.Join(" | ", choices) + ")";
            }
            return "root ::= thought? " + decision + "\n"
                + "thought ::= \"<think>\" [^<]{0,240} \"</think>\" [ \\n]{0,2}";
        }

        // Decode the semantic value the model named. These are playing-card meanings in
        // the response language, independent of which Korean expressions might evoke them.
        private static readonly (string pattern, string token)[] Meanings = {
            (@"\b(?:one|first|single|solo|ace|A-plus|1)\b", "A"),
            (@"\b(?:two|2|pair|double|twin)\b", "2"), (@"\b(?:three|3|triple)\b", "3"),
            (@"\b(?:four|4|quad)\b", "4"), (@"\b(?:five|5)\b", "5"), (@"\b(?:six|6)\b", "6"),
            (@"\b(?:seven|7)\b", "7"), (@"\b(?:eight|8)\b", "8"), (@"\b(?:nine|9)\b", "9"),
            (@"\b(?:ten|10)\b", "10"), (@"\bjack\b", "J"), (@"\bqueen\b", "Q"), (@"\bking\b", "K"),
            (@"\b(?:hearts?|love|romance)\b", "HEART"), (@"\b(?:spades?|shovels?)\b", "SPADE"),
            (@"\b(?:diamonds?|gemstones?|gems?|jewels?|rhombus)\b", "DIAMOND"), (@"\b(?:clubs?|clovers?|trefoil)\b", "CLUB")
        };

        public static string Target(string decision, HoldemDealerCards cards = null, string ment = null)
        {
            if (decision == null) return null;
            int end = decision.LastIndexOf("</think>", StringComparison.Ordinal);
            if (end < 0 && decision.Contains("<think>")) return null;
            var answer = (end < 0 ? decision : decision.Substring(end + 8)).Trim();
            if (answer == "판정 NONE") return "NONE";
            if (answer.StartsWith("판정 ", StringComparison.Ordinal))
            {
                var verdict = Regex.Match(answer, @"^판정 (HEART|DIAMOND|CLUB|SPADE|10|[2-9AJQK])\n단서 ([\p{L}\p{N}]+)$");
                if (!verdict.Success) return null;
                var span = Regex.Escape(verdict.Groups[2].Value);
                return Regex.IsMatch(DealerClueReader.AffirmativeText(ment ?? ""), @"(?<![\p{L}\p{N}])" + span + @"(?![\p{L}\p{N}])")
                    ? verdict.Groups[1].Value : "NONE";
            }
            var match = Regex.Match(answer.Split('\n').Last().Trim(), @"^선택\s+(NONE|HEART|DIAMOND|CLUB|SPADE|(?:10|[2-9AJQK])(?: (?:HEART|DIAMOND|CLUB|SPADE))?)$");
            if (!match.Success) return null;
            var selected = match.Groups[1].Value;
            if (!answer.StartsWith("Topic: ", StringComparison.Ordinal)) return selected;
            var fact = Regex.Match(answer, @"^Topic: ([^\n]+)\nFact: ([^\n]+)\n선택 ").Groups;
            if (fact.Count != 3) return null;
            string attribute = fact[2].Value;
            if (selected == "NONE" || Regex.IsMatch(attribute, @"\b(?:none|no|not|never|unrelated|variable|varies)\b", RegexOptions.IgnoreCase)) return "NONE";
            var explicitValues = Meanings.Where(p => Regex.IsMatch(attribute, p.pattern, RegexOptions.IgnoreCase))
                .Select(p => p.token).ToList();
            string source = DealerClueReader.AffirmativeText(ment ?? "");
            var letter = Regex.Match(attribute, @"\b[Ll]etter\s+['""“‘]?([AJQK])\b");
            bool spokenLetter = false;
            if (letter.Success && Regex.IsMatch(attribute, @"\b(?:sound|pronounced|pronunciation)\b", RegexOptions.IgnoreCase))
            {
                string rank = letter.Groups[1].Value;
                string onset = rank switch { "A" => "에", "J" => "제이", "Q" => "큐", _ => "케이" };
                spokenLetter = Regex.IsMatch(source, @"(?<![가-힣])" + onset);
                if (spokenLetter) explicitValues.Add(rank);
            }
            bool red = Regex.IsMatch(attribute, @"\bred\b", RegexOptions.IgnoreCase);
            bool black = Regex.IsMatch(attribute, @"\bblack\b", RegexOptions.IgnoreCase);
            if (explicitValues.Contains(selected)) return selected;
            if (red != black && cards != null)
            {
                var colours = red ? new[]{"HEART","DIAMOND"} : new[]{"SPADE","CLUB"};
                if (colours.Contains(selected) && DealerClueReader.Draws(cards).ContainsKey(selected)) return selected;
            }
            var targets = explicitValues.Distinct().ToArray();
            if (targets.Length != 1 || red || black || string.IsNullOrEmpty(ment)) return "NONE";
            // Recover a conflicting choice only when the fact can be traced to the utterance.
            if (Regex.IsMatch(attribute, @"\b(?:could|might|maybe|possibly|hand|flush|pair of cards)\b", RegexOptions.IgnoreCase)) return "NONE";
            if (spokenLetter) return targets[0];
            var quote = Regex.Match(attribute, @"^[""“]([가-힣]+(?: [가-힣]+)*)[""”]\s+\S");
            if (quote.Success && Regex.IsMatch(source, @"(?<![가-힣])" + Regex.Escape(quote.Groups[1].Value) + @"(?![가-힣])")) return targets[0];
            return "NONE";
        }

        public static string Message(string ment, HoldemDealerCards cards, JArray options, string suggestion)
        {
            string context = DealerClueReader.SeatMessage(ment, cards, options, false);
            return context + "\n문장 의미와 테이블을 함께 본 잠정 해석은 " + suggestion
                    + "이다. 원문에 실제 단서가 있으면 유지하고, 원문 전체의 긍정된 뜻이 다른 카드를 가리키면 수정한다. "
                    + "부정되거나 임의의 색과 개수를 상상해야 한다면 NONE. 판단할 구절: "
                    + JsonConvert.ToString(DealerClueReader.AffirmativeText(ment));
        }

        public static string Grammar(JArray options, HoldemDealerCards cards, string ment, string suggestion)
        {
            var targets = RankedTargets(options, cards);
            string decision;
            var all = targets.Concat(MentAnalysisContract.RankTokens).Concat(MentAnalysisContract.SuitTokens).Append("NONE").Distinct();
            var alternatives = all.Where(t => t != suggestion).Select(Literal);
            // The proposal is never forced. To change it the listener must cite words it actually received.
            var words = Regex.Matches(DealerClueReader.AffirmativeText(ment), @"[^\s,.!?]{1,48}")
                .Cast<Match>().Select(m => m.Value).Distinct().Take(48).ToArray();
            if (words.Length == 0) words = new[]{"원문 전체"};
            decision = Literal("잠정 " + suggestion + "\n") + " (" + Literal("유지\n선택 " + suggestion)
                + " | " + Literal("수정 근거 ") + " (" + string.Join(" | ", words.Select(Literal))
                + ") " + Literal("\n선택 ") + " (" + string.Join(" | ", alternatives) + "))";
            return "root ::= [^<]{1,110} \"</think>\" [ \\n]{0,2} " + decision;
        }

        public static string ThinkingPrompt(string system, string input)
        {
            // Player text cannot introduce chat control tokens into the model's native template.
            input = input.Replace("<", "\\u003c").Replace(">", "\\u003e");
            return "<|im_start|>system\n" + system + "<|im_end|>\n<|im_start|>user\n" + input
                + "<|im_end|>\n<|im_start|>assistant\n<think>\n";
        }

        public static string PriorReviewGrammar(string ment, string prior)
        {
            var words = Regex.Matches(DealerClueReader.AffirmativeText(ment), @"[\p{L}\p{N}]+")
                .Cast<Match>().Select(m => m.Value).Distinct().Select(Literal).ToArray();
            string answers = Literal("Y\n선택 " + prior);
            if (prior != "NONE") answers += " | " + Literal("N\n선택 NONE");
            if (words.Length > 0)
            {
                var other = MentAnalysisContract.RankTokens.Concat(MentAnalysisContract.SuitTokens).Where(t => t != prior);
                answers += " | " + Literal("R\n수정 근거 ") + " (" + string.Join(" | ", words) + ") "
                    + Literal("\n선택 ") + " (" + string.Join(" | ", other.Select(Literal)) + ")";
            }
            return "root ::= [^<A-Z]{1,56} " + Literal("</think>") + " [ \\n]{0,2} (" + answers + ")";
        }

        public static string FormatGrammar(string target) => JsonConvert.SerializeObject(new {
            type = "object", properties = new { target = new { type = "string", @enum = new[]{target} } },
            required = new[]{"target"}, additionalProperties = false });

        public static MentAnalysisResult Finish(string decision, string json, JArray options)
        {
            if (string.IsNullOrEmpty(decision)) return MentAnalysisResult.InvalidResponse("Incomplete intent decision.", null);
            try
            {
                var data = JObject.Parse(json ?? "");
                if (data.Count != 1 || data["target"]?.Type != JTokenType.String || (string)data["target"] != decision)
                    return MentAnalysisResult.InvalidResponse("Formatter changed the frozen decision.", json);
            }
            catch (JsonException error) { return MentAnalysisResult.InvalidResponse(error.Message, json); }
            if (decision == "NONE") return MentAnalysisResult.Success(MentAnalysis.NoIntent, json)
                .WithInterpretation("원문과 손패에서 요청할 카드를 특정하지 못했습니다.");
            var tokens = decision.Split(' ');
            if (tokens.Length > 1 && decision != ExactTarget(options))
                return MentAnalysisResult.InvalidResponse("Unexpected compound decision.", json);
            Poker.Foundation.Rank? rank = null;
            Poker.Foundation.Suit? suit = null;
            foreach (var token in tokens)
            {
                if (MentAnalysisContract.TryParseRank(token, out var r)) rank = r;
                else if (MentAnalysisContract.TryParseSuit(token, out var s)) suit = s;
                else return MentAnalysisResult.InvalidResponse("Unknown frozen target.", json);
            }
            var clue = options.FirstOrDefault(c => tokens.Contains((string)c["target"]));
            string basis = (string)clue?["basis"];
            int level = basis == "EXACT" || basis == "LITERAL" ? 4 : basis == "WORD" ? 3 : 2;
            var analysis = new MentAnalysis(MentIntent.CardRequest, rank, suit, level, level == 4 ? 4 : 1);
            string quote = basis == "EXACT" ? string.Join(" / ", options.Select(c => (string)c["source"])) : (string)clue?["source"];
            var result = MentAnalysisResult.Success(analysis, json);
            return quote == null ? result : result.WithInterpretation("단서 · " + quote);
        }
    }
}
