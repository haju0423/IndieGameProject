using System;
using System.Threading;
using System.Threading.Tasks;
using LLMUnity;
using Poker.Application;
using UnityEngine;

namespace Poker.Llm.Unity
{
    // The Host's local model interprets the utterance in the requesting seat's context.
    [DisallowMultipleComponent]
    public class LlmUnityMentAnalyzer : MonoBehaviour, IMentAnalyzer
    {
        [Tooltip("JSON 변환 에이전트")]
        [SerializeField] private LLMAgent agent;
        [SerializeField, Min(0.1f)] private float timeoutSeconds = 10f;
        [SerializeField] private bool warmupOnStart = true;

        // A timed-out response still owns the native service until Chat returns.
        private readonly SemaphoreSlim nativeGate = new SemaphoreSlim(1, 1);
        private static DealerDefinitions definitions;
        private static DealerTextPrior textPrior;
        private Task drain;
        private bool retryQuit;

        private CancellationTokenSource lifetime;
        private Task warmup;

        public bool IsReady => lifetime != null && warmup?.IsCompleted == true && IsAgentReady(agent);


        private void Awake()
        {
            UnityEngine.Application.wantsToQuit += PrepareToQuit;
            if (agent == null)
            {
                Debug.LogError($"[{nameof(LlmUnityMentAnalyzer)}] LLMAgent is not assigned.", this);
                return;
            }

            agent.slot = 0;
            agent.systemPrompt = DealerClueReader.Prompt;
            agent.grammar = DealerClueReader.Schema;
            agent.temperature = 0f;
            agent.numPredict = 192;
            agent.save = "";
        }

        private void OnEnable()
        {
            if (drain != null) return;
            lifetime = new CancellationTokenSource();
            warmup = warmupOnStart && agent != null ? WarmupAsync(lifetime.Token) : Task.CompletedTask;
        }

        private void OnDisable()
        {
            StopAcceptingRequests();
#if UNITY_EDITOR_WIN
            RetainLoadedLlamaLibraries();
#endif

        }

        private void OnDestroy() => UnityEngine.Application.wantsToQuit -= PrepareToQuit;

        private void StopAcceptingRequests()
        {
            var stop = lifetime;
            lifetime = null;
            if (stop == null) return;
            stop.Cancel();
            stop.Dispose();
        }

        public void Retire()
        {
            // Room departure can also destroy the session's hierarchy.
            transform.SetParent(null, true);
            DontDestroyOnLoad(gameObject);
            DestroyAfterDrain();
        }

        private async void DestroyAfterDrain()
        {
            await DrainAsync();
            if (this != null) Destroy(gameObject);
        }

        private Task DrainAsync()
        {
            StopAcceptingRequests();
            return drain ??= WaitForNativeResponse();
        }

        private async Task WaitForNativeResponse()
        {
            await nativeGate.WaitAsync();
            nativeGate.Release();
        }

        private bool PrepareToQuit()
        {
            if (DrainAsync().IsCompleted) return true;
            if (!retryQuit)
            {
                retryQuit = true;
                QuitAfterDrain();
            }
            return false;
        }

        private async void QuitAfterDrain()
        {
            await drain;
            UnityEngine.Application.Quit();
        }

        private async Task WarmupAsync(CancellationToken token)
        {
            try
            {
                while (!IsAgentReady(agent))
                {
                    if (agent == null || agent.llm == null || agent.llm.failed) return;
                    await Task.Delay(50, token);
                }

                // Prepare the extraction prompt before accepting the first request.
                await ChatAsync(agent, nativeGate, null, timeoutSeconds, token, warmup: true);

            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Debug.LogWarning($"[{nameof(LlmUnityMentAnalyzer)}] Warmup skipped: {ex.Message}", this);
            }
        }

        public Task<MentAnalysisResult> AnalyzeAsync(string ment, CancellationToken cancellationToken = default)
            => AnalyzeAsync(ment, null, cancellationToken);

        public Task<MentAnalysisResult> AnalyzeAsync(string ment, HoldemDealerCards cards, CancellationToken cancellationToken)
            => AnalyzeAsync(ment, cards, cancellationToken, null);

        public async Task<MentAnalysisResult> AnalyzeAsync(string ment, HoldemDealerCards cards, CancellationToken cancellationToken,
            Newtonsoft.Json.Linq.JObject sentenceScores)
        {
            if (string.IsNullOrWhiteSpace(ment)) return MentAnalysisResult.Success(MentAnalysis.NoIntent, null);
            if (agent == null) return MentAnalysisResult.Unavailable("LLMAgent is not assigned.");
            if (lifetime == null) return MentAnalysisResult.Cancelled();
            using var request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            cancellationToken = request.Token;

            if (!IsReady) return MentAnalysisResult.Unavailable("LLM is not ready.");

            string raw;
            string decision = null;
            try
            {
                if (cards != null)
                {
                    if (agent.remote || agent.llm.remote) return MentAnalysisResult.Unavailable("Seat context requires the local dealer.");
                    var options = DealerIntentReader.Options(ment);
                    if (definitions == null)
                    {
                        var source = Resources.Load<TextAsset>("Dealer/KoreanDefinitions");
                        if (source != null) definitions = new DealerDefinitions(new System.IO.MemoryStream(source.bytes, false));
                    }
                    var references = options.Count == 0 ? definitions?.Include(ment, cards, options) : null;
                    bool usePrior = sentenceScores == null && !System.Linq.Enumerable.Any(options, c => (string)c["basis"] == "EXACT");
                    var suggestion = sentenceScores == null ? null : DealerIntentReader.SuggestedTarget(sentenceScores, options, cards);
                    double margin = 0;
                    string priorEvidence = null;
                    if (usePrior)
                    {
                        if (textPrior == null)
                        {
                            var asset = Resources.Load<TextAsset>("Dealer/TextPrior");
                            if (asset != null) textPrior = new DealerTextPrior(new System.IO.MemoryStream(asset.bytes, false));
                        }
                        suggestion = textPrior?.Propose(ment, cards, options, out margin, out priorEvidence);
                        usePrior = suggestion != null;
                    }
                    var message = suggestion == null ? DealerIntentReader.Message(ment, cards, options)
                        : DealerIntentReader.Message(ment, cards, options, suggestion);
                    var grammar = suggestion == null ? DealerIntentReader.Grammar(options, cards, ment)
                        : DealerIntentReader.Grammar(options, cards, ment, suggestion);
                    if (usePrior)
                    {
                        grammar = DealerIntentReader.PriorReviewGrammar(ment, suggestion);
                        message += "\n비교할 후보와 근거 (점수는 확률이 아님): " + priorEvidence;
                        message += "\n판정 기호 Y는 잠정 해석 유지, N은 근거 부족으로 보류, R은 원문에 더 잘 맞는 다른 해석이다. "
                            + "이미 거절한 대상이나 색·개수를 상상해야 하는 말은 근거로 쓰지 않는다.";
                    }
                    if (!string.IsNullOrEmpty(references))
                        message = "사전의 가능한 뜻. 문맥에 맞는 뜻만 참고한다.\n" + references + "\n" + message;
                    raw = await ChatAsync(agent, nativeGate, message, timeoutSeconds, cancellationToken,
                        prompt: DealerIntentReader.SystemPrompt, schema: grammar, thinking: true, tokenLimit: 384, openThinking: suggestion != null || options.Count == 0,
                        priorBias: usePrior ? .5 + 5.0 * Math.Min(.8, margin) : 0);
                    decision = DealerIntentReader.Target(raw, cards, ment);
                    if (decision == null) return MentAnalysisResult.InvalidResponse("Incomplete first-pass decision.", null);
                    var json = await ChatAsync(agent, nativeGate, decision, timeoutSeconds, cancellationToken,
                        prompt: DealerIntentReader.FormatPrompt, schema: DealerIntentReader.FormatGrammar(decision), thinking: false, tokenLimit: 40);
                    var result = DealerIntentReader.Finish(decision, json, options).WithFrozenDecision(decision);
                    if (usePrior)
                    {
                        int split = raw.LastIndexOf("</think>", StringComparison.Ordinal);
                        return result.WithCandidateNotes("잠정 " + suggestion + "\n후보 " + priorEvidence + "\n" + (split < 0 ? raw : raw.Substring(split + 8).Trim()));
                    }
                    if (suggestion != null) return result.WithCandidateNotes("semantic " + suggestion);
                    return options.Count == 0
                        ? result.WithCandidateNotes(raw) : result;
                }
                raw = await ChatAsync(agent, nativeGate,
                    MentAnalysisPrompt.BuildInterpreterMessage(ment), timeoutSeconds, cancellationToken,
                    alternatives: DealerClueReader.HasCompetingClauses(ment));
            }
            catch (TimeoutException)
            {
                return MentAnalysisResult.Timeout().WithFrozenDecision(decision);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return MentAnalysisResult.Cancelled().WithFrozenDecision(decision);
            }
            catch (Exception ex)
            {
                return MentAnalysisResult.Unavailable(ex.Message).WithFrozenDecision(decision);
            }

            return DealerClueReader.Parse(ment, raw);
        }

        // Start the timeout after acquiring the agent, and keep the slot reserved until native work exits.
        private static async Task<string> ChatAsync(LLMAgent target, SemaphoreSlim gate, string message,
            float timeoutSeconds, CancellationToken cancellationToken, bool warmup = false, bool alternatives = false,
            string prompt = null, string schema = null, bool? thinking = null, int? tokenLimit = null, bool openThinking = false, double priorBias = 0)
        {
            await gate.WaitAsync(cancellationToken);
            Task<string> chat = null;
            int originalNumPredict = target.numPredict;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                // Only change native settings after the previous request has completely drained.
                target.systemPrompt = prompt ?? (alternatives ? DealerClueReader.AlternativePrompt : DealerClueReader.Prompt);
                target.grammar = schema ?? (alternatives ? DealerClueReader.AlternativeSchema : DealerClueReader.Schema);
                if (!target.remote && target.llm != null && !target.llm.remote)
                    target.llm.SetReasoning(thinking ?? target.llm.reasoning);
                if (tokenLimit.HasValue) target.numPredict = tokenLimit.Value;
                if (warmup) target.numPredict = 0;
                chat = openThinking
                    ? ThinkAsync(target, prompt, message, priorBias)
                    : target.Chat(message, null, null, false);
                Task deadline = Task.Delay(Timeout.Infinite, timeout.Token);

                if (await Task.WhenAny(chat, deadline) == chat)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return await chat;
                }

                // Return the deadline to gameplay. Cancelling the native slot while it closes its
                // response reader can abort the process; its bounded generation drains in finally.
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException($"{target.name} timed out.");
            }
            finally
            {
                if (warmup || tokenLimit.HasValue) target.numPredict = originalNumPredict;
                if (chat == null || chat.IsCompleted)
                {
                    if (chat != null && chat.IsFaulted) _ = chat.Exception;
                    gate.Release();
                }
                else
                {
                    _ = ReleaseWhenFinishedAsync(chat, gate);
                }
            }
        }

        private static async Task<string> ThinkAsync(LLMAgent agent, string prompt, string message, double priorBias)
        {
            var native = agent.llmAgent;
            var before = native.GetCompletionParameters();
            try
            {
                var parameters = new Newtonsoft.Json.Linq.JObject
                {
                    ["temperature"] = agent.temperature, ["n_predict"] = agent.numPredict, ["repeat_penalty"] = 1.0
                };
                if (priorBias > 0)
                {
                    var ids = native.Tokenize("Y");
                    if (ids.Count > 0)
                        parameters["logit_bias"] = new Newtonsoft.Json.Linq.JArray(
                            new object[] { new Newtonsoft.Json.Linq.JArray(ids[ids.Count - 1], priorBias) });
                }
                native.SetCompletionParameters(parameters);
                return await native.CompletionAsync(DealerIntentReader.ThinkingPrompt(prompt, message));
            }
            finally { native.SetCompletionParameters(before); }
        }

        private static async Task ReleaseWhenFinishedAsync(Task chat, SemaphoreSlim gate)
        {
            try { await chat.ConfigureAwait(false); }
            catch (Exception) { /* The caller has already received the timeout or cancellation. */ }
            finally { gate.Release(); }
        }

        private static bool IsAgentReady(LLMAgent target) =>
            target != null && target.llm != null && target.llm.started && !target.llm.failed;

#if UNITY_EDITOR_WIN
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ConfigureWindowsEditorBackend()
        {
            // Keep native logging from entering a managed domain during teardown.
            if (LLMUnitySetup.DebugMode < LLMUnitySetup.DebugModeType.Warning)
                LLMUnitySetup.DebugMode = LLMUnitySetup.DebugModeType.Warning;

            // tinyBLAS was observed running code after its DLL was unloaded on Play/Stop.
            var exclusions = UndreamAI.LlamaLib.LlamaLib.libraryExclusion;
            exclusions.Remove("cublas");
            if (!exclusions.Contains("tinyblas")) exclusions.Add("tinyblas");

            UnityEditor.EditorApplication.playModeStateChanged -= RetainNativeLibrariesOnExit;
            UnityEditor.EditorApplication.playModeStateChanged += RetainNativeLibrariesOnExit;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= RetainLoadedLlamaLibraries;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += RetainLoadedLlamaLibraries;
        }

        private static void RetainNativeLibrariesOnExit(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) RetainLoadedLlamaLibraries();
        }

        private static void RetainLoadedLlamaLibraries()
        {
            // The model service is disposed as usual. Keep native code mapped until the Editor exits.
            const uint pin = 1; // GET_MODULE_HANDLE_EX_FLAG_PIN
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            foreach (System.Diagnostics.ProcessModule module in process.Modules)
            {
                if (module.ModuleName.StartsWith("llamalib_win-", StringComparison.OrdinalIgnoreCase))
                    GetModuleHandleEx(pin, module.FileName, out _);
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GetModuleHandleExW",
            CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetModuleHandleEx(uint flags, string fileName, out IntPtr module);
#endif
    }
}
