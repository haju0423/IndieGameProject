public enum MentAnalysisStatus
{
    Success,
    InvalidResponse,
    Timeout,
    Cancelled,
    Unavailable
}

public readonly struct MentAnalysisResult
{
    public readonly MentAnalysisStatus Status;
    public readonly MentAnalysis Analysis;
    public readonly string RawResponse;
    public readonly string Error;
    // 확정된 해석 설명. 없으면 게임은 검증된 카드 값으로 결론을 표시한다.
    public readonly string Interpretation;
    // 미검증 후보는 최종 해석과 분리하여 Host 진단에만 보존한다.
    public readonly string CandidateNotes;

    public bool IsValid => Status == MentAnalysisStatus.Success;

    private MentAnalysisResult(MentAnalysisStatus status, MentAnalysis analysis, string rawResponse, string error, string interpretation = null, string candidateNotes = null)
    {
        Status = status;
        Analysis = analysis;
        RawResponse = rawResponse;
        Error = error;
        Interpretation = interpretation;
        CandidateNotes = candidateNotes;
    }

    public static MentAnalysisResult Success(MentAnalysis analysis, string rawResponse) =>
        new MentAnalysisResult(MentAnalysisStatus.Success, analysis, rawResponse, null);

    public static MentAnalysisResult InvalidResponse(string error, string rawResponse) =>
        new MentAnalysisResult(MentAnalysisStatus.InvalidResponse, default, rawResponse, error);

    public static MentAnalysisResult Timeout() =>
        new MentAnalysisResult(MentAnalysisStatus.Timeout, default, null, "Timed out.");

    public static MentAnalysisResult Cancelled() =>
        new MentAnalysisResult(MentAnalysisStatus.Cancelled, default, null, "Cancelled.");

    public static MentAnalysisResult Unavailable(string error) =>
        new MentAnalysisResult(MentAnalysisStatus.Unavailable, default, null, error);

    public MentAnalysisResult WithInterpretation(string interpretation) =>
        new MentAnalysisResult(Status, Analysis, RawResponse, Error, interpretation, CandidateNotes);

    public MentAnalysisResult WithCandidateNotes(string candidateNotes) =>
        new MentAnalysisResult(Status, Analysis, RawResponse, Error, Interpretation, candidateNotes);

    public override string ToString()
    {
        string body = IsValid ? $"{Status}: {Analysis}" : $"{Status}: {Error} raw={RawResponse ?? "null"}";
        if (CandidateNotes != null) body += $" | 후보: {CandidateNotes}";
        return Interpretation == null ? body : $"{body} | 해석: {Interpretation}";
    }
}
