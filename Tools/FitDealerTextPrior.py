import argparse, gzip, json, math, re, struct
from collections import Counter, defaultdict
from pathlib import Path
import numpy as np

targets = "A 2 3 4 5 6 7 8 9 10 J Q K HEART DIAMOND CLUB SPADE NONE".split()
def load(name):
    return json.loads(Path("Tools", name+".json").read_text(encoding="utf-8-sig"))
def grams(text):
    return {s[i:i+n] for word in re.findall(r"[가-힣a-z0-9]+",text.lower())
            for s in ["^"+word+"$"] for i in range(len(s))
            for n in (2,3,4,5) if i+n<=len(s)}
def fit(names):
    data=defaultdict(set)
    for name in names:
        for r in load(name):
            if r['expected'] in targets: data[r["ment"]].add(r["expected"])
    docs=[grams(m) for m in data]
    df=Counter(t for d in docs for t in d)
    vocab=sorted(t for t,n in df.items() if n>=2)
    ix={t:i for i,t in enumerate(vocab)}
    weights=np.array([math.log1p(len(docs)/df[t])**0.5 for t in vocab],dtype=np.float32)
    def vector(doc):
        x=np.zeros(len(ix),np.float32)
        kk=[ix[t] for t in doc if t in ix]
        x[kk]=weights[kk]
        return x / max(.01,np.linalg.norm(x))
    x=np.stack([vector(d) for d in docs])
    y=np.array([[float(t in v)/len(v) for t in targets] for v in data.values()],dtype=np.float32)
    # Train the weights of character features; no source utterances or hands are exported.
    k=x@x.T
    coef=x.T@np.linalg.solve(k+np.eye(len(k),dtype=np.float32)*.5,y-y.mean(0))
    return vocab, weights, coef, y.mean(0)

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Fit dealer text weights on completed training sets only.")
    parser.add_argument("output", type=Path)
    parser.add_argument("training_sets", nargs="+", help="Named input files in Tools without the .json extension")
    args = parser.parse_args()
    vocabulary, idf, coefficients, intercept = fit(args.training_sets)
    with args.output.open("wb") as raw, gzip.GzipFile(filename="", fileobj=raw, mode="wb", mtime=0) as out:
        out.write(b"DTP1")
        out.write(struct.pack("<II", len(vocabulary), len(targets)))
        out.write(intercept.astype("<f4").tobytes())
        for term, weight, row in zip(vocabulary, idf, coefficients):
            encoded = term.encode("utf-8")
            out.write(struct.pack("<H", len(encoded)) + encoded)
            out.write(struct.pack("<f", weight) + row.astype("<f4").tobytes())
    print(f"{len(vocabulary)} features, {len(targets)} labels; {args.output}")
