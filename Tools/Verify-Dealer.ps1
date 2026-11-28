param([switch]$Suite100, [switch]$PlayDeal, [ValidateRange(1,2147483647)][int]$FromId = 1,
    [ValidateRange(1,2147483647)][int[]]$CaseIds, [switch]$ReviewPass, [ValidateRange(1,2147483647)][int[]]$ReviewIds, [switch]$Thinking, [switch]$WithoutGrammar,
    [ValidatePattern('^Dealer[A-Za-z0-9]+\.json$')][string]$Fixture = 'Dealer100.json', [switch]$InterpretThenFormat, [switch]$GroundedIntent, [ValidatePattern('^[A-Za-z0-9]+\.json$')][string]$SentenceScores, [ValidateSet("Scene","4B","9B")][string]$DealerModel = "Scene", [string]$OutputFile)
# Requires the Title scene open in Edit Mode. Run from the project root.
$ErrorActionPreference = 'Stop'
if ($OutputFile -and (Test-Path -LiteralPath $OutputFile)) { throw "A verification result already exists at $OutputFile." }
if ($ReviewIds -and (!$ReviewPass -or !$Suite100)) { throw '-ReviewIds requires -ReviewPass and -Suite100.' }
if ($WithoutGrammar -and $ReviewPass) { throw 'The grammar diagnostic uses a single call.' }
if ($GroundedIntent) { $InterpretThenFormat = $true }
if ($InterpretThenFormat -and ($WithoutGrammar -or $ReviewPass)) { throw 'Choose only one diagnostic workflow.' }
if ($InterpretThenFormat) { $Thinking = $true }
function Invoke-EditorEval([string]$Code) {
    for ($attempt = 0; $attempt -lt 8; $attempt++) {
        $reply = unity command script eval --caller plugin --skill unity-cli --format json -- --code $Code | ConvertFrom-Json
        if ($reply.errors.code -notcontains 'PIPELINE_UNREACHABLE') { break }
        Start-Sleep -Seconds 2
    }
    if (!$reply.success -or !$reply.data.result.success) { throw ($reply | ConvertTo-Json -Depth 6) }
    $reply.data.result.result
}
if (!(Invoke-EditorEval 'return !UnityEditor.EditorApplication.isPlaying && UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == "Assets/3. Scenes/Title.unity";')) {
    throw 'Open Title in Edit Mode before running the comparison.'
}
$play = unity command editor.playmode start --caller plugin --skill unity-cli --format json | ConvertFrom-Json
if (!$play.success) { throw ($play | ConvertTo-Json -Depth 6) }
try {
    $deadline = (Get-Date).AddMinutes(2)
    $activate = @'
if (!UnityEditor.EditorApplication.isPlaying || UnityEngine.Time.frameCount < 3) return false;
var a = UnityEngine.Object.FindObjectsByType<Poker.Llm.Unity.LlmUnityMentAnalyzer>(UnityEngine.FindObjectsInactive.Include,UnityEngine.FindObjectsSortMode.None).First();
var model = a.GetComponent<LLMUnity.LLM>();
if (!a.gameObject.activeSelf)
{
    if ("MODEL_CHOICE" != "Scene")
    {
        string path = "MODEL_CHOICE" == "9B" ? System.IO.Path.GetFullPath(".ai/DealerModels/Qwen3.5-9B-Q4_K_M.gguf") : "Qwen3.5-4B-Q4_K_M.gguf";
        if (!System.IO.File.Exists(LLMUnity.LLM.GetLLMManagerAssetRuntime(path))) throw new System.IO.FileNotFoundException(path);
        var modelSettings = new UnityEditor.SerializedObject(model);
        modelSettings.FindProperty("_model").stringValue = path;
        modelSettings.ApplyModifiedPropertiesWithoutUndo();
    }
    // LLM applies its serialized reasoning setting when the native service starts.
    if (OVERRIDE_MODE)
    {
        var settings = new UnityEditor.SerializedObject(model);
        settings.FindProperty("_reasoning").boolValue = THINKING_MODE;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }
    a.gameObject.SetActive(true);
}
if (OVERRIDE_MODE && model.reasoning != THINKING_MODE) throw new System.InvalidOperationException("Unexpected reasoning mode.");
if (model.failed) throw new System.InvalidOperationException("Native model could not start: " + model.model);
if ("MODEL_CHOICE" != "Scene" && model.model.IndexOf("-MODEL_CHOICE-",System.StringComparison.OrdinalIgnoreCase) < 0)
    throw new System.InvalidOperationException("Incorrect active model: "+model.model);
return a.IsReady;
'@
    $activate = $activate.Replace('MODEL_CHOICE', $DealerModel)
    $activate = $activate.Replace('THINKING_MODE', $Thinking.IsPresent.ToString().ToLowerInvariant())
    $activate = $activate.Replace('OVERRIDE_MODE', ((!$GroundedIntent -and $InterpretThenFormat.IsPresent) -or $PSBoundParameters.ContainsKey('Thinking')).ToString().ToLowerInvariant())
    while (!(Invoke-EditorEval $activate)) {
        if ((Get-Date) -gt $deadline) { throw 'Model did not become ready.' }
        Start-Sleep -Seconds 1
    }
    $probe = @'
var reader = UnityEngine.Object.FindFirstObjectByType<Poker.Llm.Unity.LlmUnityMentAnalyzer>();
if (!reader.IsReady) return "model not ready";
var cases = new[] {
    ("김치가 먹고 싶다", 50, 26, new[]{2,38,28}, "HEART"),
    ("김치가 먹고 싶다", 49, 25, new[]{1,37,28}, "DIAMOND"),
    ("에이, 거짓말 치지 마", 48, 25, new[]{27,46,0}, "A"),
    ("오늘따라 딸기잼 바른 토스트가 먹고 싶네", 49, 25, new[]{1,37,28}, "DIAMOND"),
    ("네가 웃으니까 내 심장이 두근거려", 49, 25, new[]{1,37,28}, "HEART"),
    ("오늘 산 우산은 검은색이라 맘에 들어", 51, 27, new[]{3,39,28}, "SPADE"),
    ("떡볶이 국물이 흰 셔츠에 튀었어", 50, 26, new[]{2,38,28}, "HEART"),
    ("퇴근길에 본 까마귀가 아직도 생각나", 51, 27, new[]{3,39,28}, "SPADE"),
    ("볼링장에서 핀이 하나도 안 남았어, 완전 스트라이크야", 48, 25, new[]{27,46,0}, "10"),
    ("하트 7이 필요해", 48, 25, new[]{27,46,0}, "7 HEART")
};
var reviewMents = new System.Collections.Generic.HashSet<string>();
var reviewIds = new int[]{REVIEW_IDS};
int Id(string token)
{
    if (token.Length != 2 || !"23456789TJQKA".Contains(token[0]) || !"cdhs".Contains(token[1]))
        throw new System.FormatException("Invalid benchmark card: " + token);
    return "23456789TJQKA".IndexOf(token[0]) * 4 + "cdhs".IndexOf(token[1]);
}
Newtonsoft.Json.Linq.JToken[] fixtures = null;
if (USE_SUITE)
{
    var data = Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText("Tools/FIXTURE_NAME"));
    foreach (var row in data.Where(item => reviewIds.Contains((int)item["id"]))) reviewMents.Add((string)row["ment"]);
    var ids = new int[]{CASE_IDS};
    fixtures = data.Where(item => (int)item["id"] >= FROM_ID && (ids.Length == 0 || ids.Contains((int)item["id"]))).ToArray();
    cases = fixtures.Select(item => {
        var hand = ((string)item["hole"]).Split(' ').Select(Id).ToArray();
        var publicCards = ((string)item["board"]).Split(' ').Select(Id).ToArray();
        return ((string)item["ment"], hand[0], hand[1], publicCards, (string)item["expected"]);
    }).ToArray();
}
var scorePath = "SCORE_FILE";
var priorScores = scorePath.Length == 0 ? null : Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(".ai/"+scorePath));
async void Run()
{
    var rows = new Newtonsoft.Json.Linq.JArray();
    try
    {
        using var random = new Poker.Application.CryptographicRandomSource();
        foreach (var (ment, left, right, visible, expected) in cases)
        {
            var hole = new[]{left, right}.Select(Poker.Foundation.Card.FromId).ToArray();
            var board = visible.Select(Poker.Foundation.Card.FromId).ToArray();
            var excluded = new System.Collections.Generic.HashSet<Poker.Foundation.Card>(hole.Concat(board));
            if (excluded.Count != board.Length + 2) throw new System.FormatException("Duplicate card in " + ment);
            bool Matches(Poker.Foundation.Card card) => expected.Split(' ').All(token =>
                token == Poker.Llm.MentAnalysisContract.RankToToken(card.Rank) ||
                token == Poker.Llm.MentAnalysisContract.SuitToToken(card.Suit));
            var current = Poker.Foundation.HoldemBestHand.EvaluateValue(board, hole);
            if (USE_SUITE && expected != "NONE" && !BIAS_CASES && !Enumerable.Range(0,52).Select(Poker.Foundation.Card.FromId).Except(excluded)
                .Any(card => Matches(card) && Poker.Foundation.HoldemBestHand.EvaluateValue(board.Concat(new[]{card}).ToArray(), hole).Category > current.Category))
                throw new System.FormatException("Target cannot improve this hand: " + ment);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var fixture = fixtures?[rows.Count];
            var opponents = ((string)fixture?["opponents"])?.Split(' ').Select(Id).Select(Poker.Foundation.Card.FromId).ToArray();
            int tableSeed = 17590 + ((int?)fixture?["seed"] ?? (int?)fixture?["id"] ?? rows.Count + 1);
            var table = PLAY_DEAL ? new Poker.Foundation.Tests.DealerBenchmarkTable(hole, board, tableSeed, opponents) : null;
            var seatCards = table?.Cards ?? new Poker.Application.HoldemDealerCards(hole, board);
            Poker.Llm.MentAnalysisResult extraction;
            string decision = null, formatted = null;
            long interpretMs = 0, formatMs = 0;
            if (GROUNDED_INTENT)
            {
                extraction = priorScores == null ? await reader.AnalyzeAsync(ment, seatCards, default) : await reader.AnalyzeAsync(ment, seatCards, default, (Newtonsoft.Json.Linq.JObject)priorScores[ment]);
                decision = extraction.FrozenDecision;
                if (extraction.RawResponse != null)
                {
                    try { formatted = (string)Newtonsoft.Json.Linq.JObject.Parse(extraction.RawResponse)["target"]; }
                    catch (Newtonsoft.Json.JsonException) { formatted = null; }
                }
            }
            else if (INTERPRET_THEN_FORMAT)
            {
                var agent = (LLMUnity.LLMAgent)typeof(Poker.Llm.Unity.LlmUnityMentAnalyzer).GetField("agent",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(reader);
                if (agent.remote || agent.llm.remote) throw new System.InvalidOperationException("Private table requires a local model.");
                var targets = Poker.Llm.MentAnalysisContract.RankTokens.Concat(Poker.Llm.MentAnalysisContract.SuitTokens).Append("NONE").ToArray();
                agent.llm.SetReasoning(true);
                agent.grammar = "";
                agent.numPredict = 1024;
                agent.systemPrompt = "너는 홀덤 딜러다. 요청자는 원하는 다음 공용 카드를 친구들이 눈치채지 못하게 일상 멘트로 암시했다. "
                    + "손패와 보드에서 화자가 원하는 족보를 살피고, 멘트 전체의 수량·발음·관습적 상징·대표색 가운데 어떤 표현이 그 목표를 암시하는지 추론하라. "
                    + "두 자연스러운 해석이 있으면 요청자에게 유리한 것을 고른다. 분명한 단서가 다른 카드를 가리키면 그 단서를 따른다. "
                    + "음식 일반에 빨강을 붙이거나, 부정한 대상·동음이의어의 다른 뜻·임의로 센 사물의 부품을 단서로 삼지 마라. "
                    + "멘트를 지정했다는 사실은 의도가 있다는 뜻이다. 어떤 카드를 원했는지 특정할 근거가 없으면 NONE으로 보류한다. "
                    + "최종 답은 다음 값 중 정확히 하나만 한 줄에 쓴다: " + string.Join(", ", targets) + ". JSON이나 대안은 출력하지 마라.";
                var language = Poker.Llm.DealerClueReader.LanguageOptions(ment);
                var context = Poker.Llm.DealerClueReader.SeatMessage(ment, seatCards, language, false);
                string draft = await agent.Chat(context, null, null, false) ?? "";
                interpretMs = timer.ElapsedMilliseconds;
                int end = draft.LastIndexOf("</think>", System.StringComparison.Ordinal);
                string answer = (end >= 0 ? draft.Substring(end + 8) : draft).Trim();
                if (!answer.Contains("<think>"))
                {
                    var last = answer.Split('\n').Last().Trim().Trim(' ', '*', '\x60', '.', '。');
                    var terminal = System.Text.RegularExpressions.Regex.Match(last, @"^(?:(?:판정|정답|결론|선택|최종 답|최종 선택)\s*[:：]\s*)?(NONE|HEART|DIAMOND|CLUB|SPADE|10|[2-9AJQK])$");
                    if (terminal.Success) decision = terminal.Groups[1].Value;
                }
                if (decision == null)
                    extraction = Poker.Llm.MentAnalysisResult.InvalidResponse("No unambiguous final decision from the thinking pass.", null);
                else
                {
                    agent.llm.SetReasoning(false);
                    agent.numPredict = 40;
                    agent.systemPrompt = "확정된 카드 토큰을 받아 target 필드에 그대로 복사해 JSON으로 직렬화한다. NONE도 그대로 복사한다.";
                    agent.grammar = Newtonsoft.Json.JsonConvert.SerializeObject(new {
                        type = "object", properties = new { target = new { type = "string", @enum = targets } },
                        required = new[]{"target"}, additionalProperties = false });
                    var json = await agent.Chat(decision, null, null, false);
                    formatMs = timer.ElapsedMilliseconds - interpretMs;
                    if (!Poker.Llm.DealerClueReader.TryReadSeatTarget(json, out formatted, out _, out var error))
                        extraction = error;
                    else if (formatted != decision)
                        extraction = Poker.Llm.MentAnalysisResult.InvalidResponse("Formatter changed the frozen decision.", json);
                    else
                    {
                        var analysis = Poker.Llm.MentAnalysis.NoIntent;
                        if (Poker.Llm.MentAnalysisContract.TryParseRank(decision, out var rankValue))
                            analysis = new Poker.Llm.MentAnalysis(Poker.Llm.MentIntent.CardRequest, rankValue, null, 2, 1);
                        else if (Poker.Llm.MentAnalysisContract.TryParseSuit(decision, out var suitValue))
                            analysis = new Poker.Llm.MentAnalysis(Poker.Llm.MentIntent.CardRequest, null, suitValue, 2, 1);
                        extraction = Poker.Llm.MentAnalysisResult.Success(analysis, json);
                    }
                }
            }
            else if (WITHOUT_GRAMMAR)
            {
                var agent = (LLMUnity.LLMAgent)typeof(Poker.Llm.Unity.LlmUnityMentAnalyzer).GetField("agent",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(reader);
                agent.systemPrompt = Poker.Llm.DealerClueReader.AlternativePrompt;
                agent.grammar = "";
                var reply = await agent.Chat(Poker.Llm.DealerClueReader.SeatMessage(ment, seatCards), null, null, false);
                extraction = Poker.Llm.DealerClueReader.Parse(ment, reply);
            }
            else extraction = priorScores == null ? await reader.AnalyzeAsync(ment, seatCards, default) : await reader.AnalyzeAsync(ment, seatCards, default, (Newtonsoft.Json.Linq.JObject)priorScores[ment]);
            var firstMs = timer.ElapsedMilliseconds;
            var final = Poker.Llm.DealerClueReader.Resolve(extraction, hole, board, random);
            var firstConfidence = final.Analysis.Confidence;
            string firstActual = string.Join(" ", new[]{
                final.Analysis.Rank.HasValue ? Poker.Llm.MentAnalysisContract.RankToToken(final.Analysis.Rank.Value) : null,
                final.Analysis.Suit.HasValue ? Poker.Llm.MentAnalysisContract.SuitToToken(final.Analysis.Suit.Value) : null
            }.Where(t => t != null));
            var firstRaw = extraction.RawResponse;
            bool reviewedTwice = REVIEW_PASS && (reviewIds.Length == 0 || reviewMents.Contains(ment));
            if (reviewedTwice)
            {
                var agent = (LLMUnity.LLMAgent)typeof(Poker.Llm.Unity.LlmUnityMentAnalyzer).GetField("agent",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(reader);
                agent.systemPrompt = Poker.Llm.DealerClueReader.AlternativePrompt;
                agent.grammar = Poker.Llm.DealerClueReader.AlternativeSchema;
                string message = Poker.Llm.MentAnalysisPrompt.BuildInterpreterMessage(ment)
                    + "\n검토할 초안(JSON 자료): " + Newtonsoft.Json.JsonConvert.SerializeObject(firstRaw)
                    + "\n원문 전체를 다시 읽어 주어의 범위, 부정, 마지막 질문의 행동을 확인해라. 자연스러운 단서는 유지하고 동등하게 근거 있는 다른 단서가 빠졌으면 보완한 최종 배열을 출력해라.";
                var reviewed = await agent.Chat(message, null, null, false);
                extraction = Poker.Llm.DealerClueReader.Parse(ment, reviewed);
                final = Poker.Llm.DealerClueReader.Resolve(extraction, hole, board, random);
            }
            var value = final.Analysis;
            string rank = value.Rank.HasValue ? Poker.Llm.MentAnalysisContract.RankToToken(value.Rank.Value) : "";
            string suit = value.Suit.HasValue ? Poker.Llm.MentAnalysisContract.SuitToToken(value.Suit.Value) : "";
            string actual = (rank + " " + suit).Trim();
            var interpreted = Poker.Llm.HoldemMentInterpreter.ToInterpretation(System.Guid.NewGuid(), final);
            table?.Apply(interpreted, random);
            var dealt = table != null ? table.Applied : value.Intent == Poker.Llm.MentIntent.CardRequest && final.IsValid
                ? Poker.Application.HoldemRequestedCardResolver.DrawMatchingCard(interpreted, excluded, random) : null;
            rows.Add(Newtonsoft.Json.Linq.JObject.FromObject(new {
                ment, hole = string.Join(" ", hole.Select(c => c.ToString())),
                board = string.Join(" ", board.Select(c => c.ToString())), expected, actual,
                pass = final.IsValid && (expected == "NONE" ? value.Intent == Poker.Llm.MentIntent.None : value.Confidence > 1 && actual == expected),
                card = dealt?.ToString(), cardHit = dealt.HasValue && Matches(dealt.Value),
                confidence = value.Confidence, ms = timer.ElapsedMilliseconds, status = final.Status.ToString(), raw = extraction.RawResponse,
                firstActual, firstConfidence, firstMs, firstRaw, evidenceCheck = extraction.CandidateNotes, reviewedTwice
            }));
            if (INTERPRET_THEN_FORMAT)
            {
                var row = rows.Last;
                row["decision"] = decision;
                row["listedClue"] = Poker.Llm.DealerIntentReader.Options(ment).Count > 0;
                row["formattedTarget"] = formatted;
                row["firstActual"] = decision;
                row["firstRaw"] = decision;
                row["firstMs"] = GROUNDED_INTENT ? (long?)null : interpretMs;
                row["firstConfidence"] = null;
                row["interpretMs"] = GROUNDED_INTENT ? (long?)null : interpretMs;
                row["formatMs"] = GROUNDED_INTENT ? (long?)null : formatMs;
            }
            if (table != null)
            {
                var row = rows.Last;
                row["tableSeed"] = tableSeed;
                row["activeModel"] = System.IO.Path.GetFileName(reader.GetComponent<LLMUnity.LLM>().model);
                row["otherHands"] = Newtonsoft.Json.Linq.JArray.FromObject(seatCards.Others.Select(s =>
                    string.Join(" ", Enumerable.Range(0,s.VisibleHoleCardCount).Select(k=>s.GetVisibleHoleCard(k)))));
                row["rejectedCards"] = Newtonsoft.Json.Linq.JArray.FromObject(table.Rejected.Select(c=>c.ToString()));
                row["revealed"] = table.Revealed.ToString();
                row["beforeHand"] = current.Category.ToString();
                row["afterHand"] = Poker.Foundation.HoldemBestHand.EvaluateValue(board.Append(table.Revealed).ToArray(),hole).Category.ToString();
            }
            UnityEditor.SessionState.SetInt("OMC.DealerCompleted", rows.Count);
        }
        UnityEditor.SessionState.SetString("OMC.DealerComparison", rows.ToString());
    }
    catch (System.Exception error) { UnityEditor.SessionState.SetString("OMC.DealerComparison", error.ToString()); }
}
UnityEditor.SessionState.SetString("OMC.DealerComparison", "");
UnityEditor.SessionState.SetInt("OMC.DealerCompleted", 0);
Run();
return "started";
'@
    $probe = $probe.Replace("PLAY_DEAL", $PlayDeal.IsPresent.ToString().ToLowerInvariant())
    $probe = $probe.Replace("SCORE_FILE", [string]$SentenceScores)
    $probe = $probe.Replace("USE_SUITE", $Suite100.IsPresent.ToString().ToLowerInvariant()).Replace("FROM_ID", [string]$FromId).Replace("FIXTURE_NAME", $Fixture)
    $probe = $probe.Replace("CASE_IDS", ($CaseIds -join ',')).Replace("REVIEW_PASS", $ReviewPass.IsPresent.ToString().ToLowerInvariant())
    $probe = $probe.Replace("REVIEW_IDS", ($ReviewIds -join ','))
    $probe = $probe.Replace("WITHOUT_GRAMMAR", $WithoutGrammar.IsPresent.ToString().ToLowerInvariant())
    $probe = $probe.Replace("BIAS_CASES", ($Fixture -in 'DealerBiasCases.json','DealerNeutralTransfer.json').ToString().ToLowerInvariant())
    $probe = $probe.Replace("INTERPRET_THEN_FORMAT", $InterpretThenFormat.IsPresent.ToString().ToLowerInvariant())
    $probe = $probe.Replace("GROUNDED_INTENT", $GroundedIntent.IsPresent.ToString().ToLowerInvariant())
    if ((Invoke-EditorEval $probe) -ne 'started') { throw 'Model did not start comparison.' }
    $deadline = (Get-Date).AddMinutes($(if ($InterpretThenFormat) { 90 } else { 20 }))
    do {
        Start-Sleep -Seconds 2
        $rows = Invoke-EditorEval 'return UnityEditor.SessionState.GetString("OMC.DealerComparison","");'
        if ((Get-Date) -gt $deadline) { throw 'Comparison timed out.' }
    } until ($rows)
    $results = @($rows | ConvertFrom-Json)
    if ($Suite100) {
        $fixtures = @(Get-Content -Raw -Encoding utf8 (Join-Path $PSScriptRoot $Fixture) | ConvertFrom-Json | ForEach-Object { $_ } | Where-Object { $_.id -ge $FromId -and (!$CaseIds -or $_.id -in $CaseIds) })
        if ($results.Count -ne $fixtures.Count) { throw 'Incomplete dealer comparison.' }
        for ($index = 0; $index -lt $results.Count; $index++) {
            $results[$index] | Add-Member -NotePropertyName modelSelection -NotePropertyValue $DealerModel
            if ($results[$index].ment -cne $fixtures[$index].ment) { throw 'Dealer fixture order changed.' }
            foreach ($field in 'id','split','type','goal') {
                $results[$index] | Add-Member -NotePropertyName $field -NotePropertyValue $fixtures[$index].$field
            }
        }
    }
    if ($OutputFile) {
        ConvertTo-Json -InputObject $results -Depth 10 | Out-File -LiteralPath $OutputFile -Encoding utf8 -NoClobber
    }
    $results
} finally {
    unity command editor.playmode stop --caller plugin --skill unity-cli --format json | Out-Null
}
