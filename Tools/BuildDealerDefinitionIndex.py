"""Build a clue-independent Korean dictionary index from NIKL definitions (CC BY-SA 2.0 KR)."""
from concurrent.futures import ThreadPoolExecutor
import urllib.request
import argparse
import gzip
import io
import json
from pathlib import Path
import re

# Only card meanings, cardinal names and suit colours. These patterns inspect dictionary
# definitions; never match the player's Korean words or any benchmark text.
NUMBERS = "two three four five six seven eight nine ten".split()
PATTERNS = [(str(i), rf"\b(?:{i}|{n})\b") for i, n in enumerate(NUMBERS, 2)]
PATTERNS += [
    ("A", r"\b(?:alone|solo|single|only one|one by oneself|first place|ace)\b"),
    ("2", r"\b(?:pair|twins?|double|dual)\b"), ("3", r"\b(?:triple|trio|triangular)\b"),
    ("4", r"\b(?:quadruple|quartet|square-shaped|rectangular)\b"),
    ("J", r"\bjack\b"), ("Q", r"\bqueen\b"), ("K", r"\bking\b"),
    ("HEART", r"\b(?:heart|love|romance)\b"),
    ("DIAMOND", r"\b(?:diamond|gemstone|gem|jewel|rhombus)\b"),
    ("SPADE", r"\b(?:spade|shovel|trowel)\b"), ("CLUB", r"\b(?:clover|trefoil)\b"),
    ("RED", r"\b(?:red|reddish|scarlet|crimson)\b"), ("BLACK", r"\b(?:black|blackish)\b"),
]
PATTERNS = [(target, re.compile(pattern,re.I)) for target,pattern in PATTERNS]

REV = "42c0d01889f34536e9cf94fe57f62bd2055b1bde"
def val(node, key):
    f = node.find(f"feat[@att='{key}']")
    return f.get("val", "") if f is not None else ""

def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "OneMoreCard-dealer-gloss-eval", "Accept-Encoding": "gzip"})
    with urllib.request.urlopen(request, timeout=90) as response:
        data = response.read()
        return gzip.decompress(data) if response.headers.get("Content-Encoding") == "gzip" else data

def entries(url):
    from lxml import etree as ET
    out = []
    for _, node in ET.iterparse(io.BytesIO(fetch(url)), events=("end",), tag="LexicalEntry", recover=True, no_network=True, load_dtd=False):
        if node.tag != "LexicalEntry":
            continue
        lemma = val(node.find("Lemma"), "writtenForm") if node.find("Lemma") is not None else ""
        if len(lemma) > 1 and val(node,"partOfSpeech") in {"명사","수사","관형사","고유 명사","동사","형용사"}:
            for sense in node.findall("Sense"):
                eng = next((x for x in sense.findall("Equivalent") if val(x, "language") == "영어"), None)
                if eng is None:
                    continue
                out.append((lemma, (val(node,"partOfSpeech"),val(sense, "definition"),val(eng,"lemma"),val(eng,"definition"))))
        node.clear()
    return out

def download():
    url = "https://api.github.com/repos/spellcheck-ko/korean-dict-nikl/contents/krdict?ref=" + REV
    files = [x["download_url"] for x in json.loads(fetch(url)) if x["name"].endswith(".xml")]
    data = {}
    with ThreadPoolExecutor(max_workers=3) as pool:
        for part in pool.map(entries, files):
            for key, entry in part:
                data.setdefault(key, []).append(entry)
    return data


def features(text):
    return list(dict.fromkeys(target for target,p in PATTERNS if p.search(text)))

def build(data, output):
    records = []
    for word,senses in sorted(data.items()):
        if not re.fullmatch("[가-힣]{2,16}",word):
            continue
        for pos,ko,lemma,en in senses:
            # Definitions of a grammatical construction or figurative usage often describe
            # another person or count metalinguistically. Preserve the gloss for context.
            head=features(lemma)
            direct=features(en) if pos=="명사" and not en.lower().startswith(("an expression","a word used","a bound noun")) else []
            targets=list(dict.fromkeys(head+direct))
            # Store enough to quote a source and disambiguate homonyms. No examples/media.
            fields=[word,lemma,ko," ".join(head)," ".join(targets)]
            records.append("\t".join(re.sub(r"\s+", " ", field).strip() for field in fields))
    with output.open("wb") as f, gzip.GzipFile(filename="",fileobj=f,mode="wb",mtime=0) as z:
        z.write(("\n".join(records)+"\n").encode("utf8"))
    return len(records)

if __name__ == "__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("--input", type=Path, help="Optional cached headword-to-senses JSON.gz")
    args = parser.parse_args()
    if args.input:
        with gzip.open(args.input, "rt", encoding="utf8") as source:
            data = json.load(source)
    else:
        data = download()
    print(build(data, args.output), "senses")
