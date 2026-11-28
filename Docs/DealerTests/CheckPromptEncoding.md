# CheckPromptEncoding

개발 진단 · 6건 · 원본 기록 .ai/CheckPromptEncoding.json

¹ 초기 실험의 카드 열은 선택기 출력이다. 실제 공개는 세션이 기록한 보드만 표시한다. —는 값이 저장되지 않았거나 해당 단계가 적용되지 않은 경우다.

| # | 멘트 | 내 패 | 공용 패 | 예상 의도 | 딜러 판정 | 요청 적용 카드¹ | 실제 공개 | 채점 | 상황·비고 | 지연(ms) |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | In the phrase "the queen came to dinner", is a queen mentioned? | — | — | — | YES | — | — | 진단 | raw | — |
| 2 | In the phrase "the queen came to dinner", is a queen mentioned? | — | — | — | YES | — | — | 진단 | tokens | — |
| 3 | In the phrase "an empty cup on my desk", is a queen mentioned? | — | — | — | NO | — | — | 진단 | raw | — |
| 4 | In the phrase "an empty cup on my desk", is a queen mentioned? | — | — | — | NO | — | — | 진단 | tokens | — |
| 5 | 영화 퀸카로 살아남는 법 다시 볼 사람. Is there a pun on queen in this message? | — | — | — | NO | — | — | 진단 | raw | — |
| 6 | 영화 퀸카로 살아남는 법 다시 볼 사람. Is there a pun on queen in this message? | — | — | — | NO | — | — | 진단 | tokens | — |
