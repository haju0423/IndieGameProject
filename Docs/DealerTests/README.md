# AI 딜러 테스트 결과

최종 4B 구성에서 18·19회차의 의도 적중은 186/200, 실제 공개는 185/200, 대조 오채택은 0/40이었다. 테스트용으로 작성한 문장을 사용했다. 아래 링크는 멘트별 결과 표를 연다.

## 새 대화 회차

| 회차 | 의도 적중 /100 | 대조 오채택 /20 | 기술 오류 /120 | 실제 요청 공개 /100 |
|---|---|---|---|---|
| [1회차](DealerFresh1Result.md) | 48 | 16 | 14 | — |
| [2회차](DealerFresh2Result.md) | 37 | 3 | 0 | — |
| [3회차](DealerFresh3Result.md) | 65 | 2 | 0 | — |
| [4회차](DealerFresh4Result.md) | 50 | 8 | 8 | — |
| [5회차](DealerFresh5Result.md) | 74 | 20 | 0 | — |
| [6회차](DealerFresh6Result.md) | 38 | 20 | 0 | — |
| [7회차](DealerFresh7Result.md) | 15 | 20 | 0 | — |
| [8회차](DealerFresh8OpenJudgment.md) | 67 | 20 | 0 | — |
| [9회차](DealerFresh9Result.md) | 59 | 3 | 0 | — |
| [10회차](DealerFresh10Result.md) | 86 | 1 | 6 | — |
| [11회차](DealerFresh11Result.md) | 93 | 1 | 0 | 93 |
| [12회차](DealerFresh12Result.md) | 91 | 1 | 0 | 91 |
| [13회차](DealerFresh13Result.md) | 88 | 0 | 0 | 88 |
| [14회차](DealerFresh14Result.md) | 96 | 9 | 0 | 95 |
| [15회차](DealerFresh15Result.md) | 91 | 3 | 0 | 91 |
| [16회차](DealerFresh16Result.md) | 87 | 3 | 0 | 87 |
| [17회차](DealerFresh17Result.md) | 91 | 4 | 0 | 90 |
| [18회차](DealerFresh18Result.md) | 92 | 0 | 0 | 91 |
| [19회차](DealerFresh19Result.md) | 94 | 0 | 0 | 94 |

8회차는 별도 자유판정 실험 결과다. 실제 공개 기록은 11회차부터 있다. 오채택은 성공 응답에서 카드를 잘못 요청한 횟수이며 기술 오류는 별도로 집계했다.

## 이전 비교

| 실험 | 기록 수 |
|---|---|
| [100PriorIntent](Dealer100PriorIntent.md) | 100 |
| [BiasCasesGroundedIntent](DealerBiasCasesGroundedIntent.md) | 60 |
| [BiasCasesIntentComparison](DealerBiasCasesIntentComparison.md) | 60 |
| [BiasCasesIntentFinal](DealerBiasCasesIntentFinal.md) | 60 |
| [BiasCasesPriorIntent](DealerBiasCasesPriorIntent.md) | 60 |
| [BiasCasesThinkingFormat](DealerBiasCasesThinkingFormat.md) | 60 |
| [BiasOpenR1](DealerBiasOpenR1.md) | 60 |
| [BiasResults](DealerBiasResults.md) | 60 |
| [ContextComparison](DealerContextComparison.md) | 100 |
| [Friends100GroundedIntent](DealerFriends100GroundedIntent.md) | 100 |
| [Friends100IntentComparison](DealerFriends100IntentComparison.md) | 100 |
| [Friends100IntentFinal](DealerFriends100IntentFinal.md) | 100 |
| [Friends100PriorIntent](DealerFriends100PriorIntent.md) | 100 |
| [Friends100ThinkingFormat](DealerFriends100ThinkingFormat.md) | 100 |
| [FriendsHandAwareResults](DealerFriendsHandAwareResults.md) | 100 |
| [InterpretThenFormat](DealerInterpretThenFormat.md) | 18 |
| [NeutralTransferIntentFinal](DealerNeutralTransferIntentFinal.md) | 10 |
| [NeutralTransferPriorIntent](DealerNeutralTransferPriorIntent.md) | 10 |
| [RankSuitPairGroundedIntent](DealerRankSuitPairGroundedIntent.md) | 2 |
| [RankSuitPairIntentComparison](DealerRankSuitPairIntentComparison.md) | 2 |
| [RankSuitPairIntentFinal](DealerRankSuitPairIntentFinal.md) | 2 |
| [RankSuitPairPriorIntent](DealerRankSuitPairPriorIntent.md) | 2 |
| [RankSuitPairRankedIntent](DealerRankSuitPairRankedIntent.md) | 2 |
| [ThinkingComparison](DealerThinkingComparison.md) | 36 |

## 교차·재검사

| 실험 | 기록 수 |
|---|---|
| [HandSwap4BResult](DealerHandSwap4BResult.md) | 16 |
| [HandSwap9BResult](DealerHandSwap9BResult.md) | 16 |
| [HandSwapContextResult](DealerHandSwapContextResult.md) | 16 |
| [KnownFailuresRegressionResult](DealerKnownFailuresRegressionResult.md) | 24 |

## 초기 기록

| 실험 | 기록 수 |
|---|---|
| [초기 프로토타입 전후](LegacyPrototype.md) | 84 |
| [초기 친구 대화 100건](LegacyFriends.md) | 100 |

## 개발 진단

| 실험 | 기록 수 |
|---|---|
| [DealerBinaryDev](DealerBinaryDev.md) | 11 |
| [DealerDecodeDev](DealerDecodeDev.md) | 33 |
| [DealerNewDecisionDev](DealerNewDecisionDev.md) | 11 |
| [DealerIntentProbeResults](DealerIntentProbeResults.md) | 36 |
| [DealerDeepRead](DealerDeepRead.md) | 8 |
| [DealerRuntimeCheck](DealerRuntimeCheck.md) | 6 |
| [OpenDiagnostic](OpenDiagnostic.md) | 4 |
| [OpenDiagnostic2](OpenDiagnostic2.md) | 30 |
| [OpenDiagnostic3](OpenDiagnostic3.md) | 36 |
| [OpenDiagnostic4](OpenDiagnostic4.md) | 36 |
| [OpenFactCPU](OpenFactCPU.md) | 11 |
| [CheckPromptEncoding](CheckPromptEncoding.md) | 6 |

## 원본 기록 범위

Tools의 채점 결과 47개 파일에 3656행이 있다. 초기 보고서와 별도 개발 진단은 위에 구분했다. 같은 상황의 재실행도 각 실행의 한 행으로 센다. 특징 벡터·잠정 점수 캐시와 실행 모드 점검은 딜러 판정 건수에서 제외했다. 9B 중단 실행은 120건 중 101건까지 진행됐으나 개별 결과가 저장되지 않아 행별 성적을 복구할 수 없다.

[Unity EditMode 415건 개별 결과](EditMode.md)

## 초기 설정 비교 요약

| 설정 | 적중 | 유효 응답 | 시간 | 비고 |
|---|---|---|---|---|
| 기존 | 17 / 24 | 24 / 24 | 3.66초 | 24개 완료 |
| 중간안 1 | 14 / 24 | 23 / 24 | 6.05초 | 24개 완료 |
| 중간안 2 | 19 / 24 | 24 / 24 | 8.15초 | 24개 완료 |
| 중간안 3 | 1 / 24 | 8 / 24 | 3.76초 | 24개 완료 |
| 중간안 4 | 18 / 24 | 23 / 24 | 5.78초 | 24개 완료 |
| 중간안 5 | 19 / 24 | 24 / 24 | 4.41초 | 24개 완료 |
| 중간안 6 | 11 / 24 | 19 / 24 | 7.35초 | 24개 완료 |
| 중간안 7 | 12 / 24 | 23 / 24 | 8.48초 | 24개 완료 |
| 수정안 (최종) | 22 / 24 | 24 / 24 | 6.76초 | 24개 완료 |
