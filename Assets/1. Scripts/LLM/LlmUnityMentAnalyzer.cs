using System;
using System.Threading;
using System.Threading.Tasks;
using Poker.Foundation;

// The standalone test scene has no table. Use the gameplay reader with an empty board.
public class LlmUnityMentAnalyzer : Poker.Llm.Unity.LlmUnityMentAnalyzer, IMentAnalyzer
{
    public new async Task<MentAnalysisResult> AnalyzeAsync(string ment, CancellationToken cancellationToken = default)
    {
        var clues = await base.AnalyzeAsync(ment, cancellationToken);
        switch (clues.Status)
        {
            case Poker.Llm.MentAnalysisStatus.Cancelled: return MentAnalysisResult.Cancelled();
            case Poker.Llm.MentAnalysisStatus.Timeout: return MentAnalysisResult.Timeout();
            case Poker.Llm.MentAnalysisStatus.Unavailable: return MentAnalysisResult.Unavailable(clues.Error);
            case Poker.Llm.MentAnalysisStatus.InvalidResponse: return MentAnalysisResult.InvalidResponse(clues.Error, clues.RawResponse);
        }
        using var random = new Poker.Application.CryptographicRandomSource();
        var result = Poker.Llm.DealerClueReader.Resolve(clues, Array.Empty<Poker.Foundation.Card>(), Array.Empty<Poker.Foundation.Card>(), random);
        var analysis = result.Analysis;
        if (analysis.Intent != Poker.Llm.MentIntent.CardRequest) return MentAnalysisResult.Success(MentAnalysis.NoIntent, result.RawResponse);
        int? rank = analysis.Rank.HasValue ? Array.IndexOf(MentAnalysisContract.RankTokens, Poker.Llm.MentAnalysisContract.RankToToken(analysis.Rank.Value)) + 1 : (int?)null;
        Suit? suit = null;
        if (analysis.Suit.HasValue && MentAnalysisContract.TryParseSuit(Poker.Llm.MentAnalysisContract.SuitToToken(analysis.Suit.Value), out var value))
            suit = value;
        return MentAnalysisResult.Success(new MentAnalysis(MentIntent.CardRequest, rank, suit, analysis.Confidence, analysis.Explicitness), result.RawResponse)
            .WithCandidateNotes(result.CandidateNotes).WithInterpretation(result.Interpretation);
    }
}
