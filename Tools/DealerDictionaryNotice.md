# Korean Definitions

`Assets/Resources/Dealer/KoreanDefinitions.bytes` contains adapted definitions and English equivalents from the National Institute of Korean Language's Korean Basic Dictionary (국립국어원 한국어기초사전). The compressed data and its adaptations are distributed under [CC BY-SA 2.0 KR](https://creativecommons.org/licenses/by-sa/2.0/kr/).

The source is the [Korean Basic Dictionary](https://krdict.korean.go.kr/) as archived by [spellcheck-ko at commit 42c0d01889f34536e9cf94fe57f62bd2055b1bde](https://github.com/spellcheck-ko/korean-dict-nikl/tree/42c0d01889f34536e9cf94fe57f62bd2055b1bde/krdict). The index selects headwords, Korean definitions and English equivalents, normalizes whitespace, and annotates references to playing-card concepts. It omits usage examples and media.

Rebuild from the pinned XML source with Python and lxml using the following command.

    python Tools/BuildDealerDefinitionIndex.py Assets/Resources/Dealer/KoreanDefinitions.bytes
