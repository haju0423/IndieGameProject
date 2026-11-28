"""Summarize a completed Verify-Dealer run and trace each miss through the deal."""
import argparse
import json
import re
from collections import Counter
from pathlib import Path


def review(path, show_misses):
    rows = json.loads(path.read_text(encoding="utf-8-sig"))
    positives = [row for row in rows if row["type"] == "intent"]
    controls = [row for row in rows if row["type"] == "control"]
    if len(positives) != 100 or len(controls) != 20 or len({r["id"] for r in rows}) != 120:
        raise ValueError(f"{path} requires 100 intents and 20 controls with unique IDs")
    correct = sum(r["pass"] for r in positives)
    accepted_controls = sum(bool(r["actual"]) and r["status"] == "Success" for r in controls)
    failures = Counter(r["status"] for r in rows if r["status"] != "Success")
    print(f"{path.name}: intent {correct}/100, false accepts {accepted_controls}/20, "
          f"valid abstentions {sum(r['pass'] for r in controls)}/20, errors {dict(failures)}")
    reviews = []
    for row in rows:
        prior = re.match(r"^잠정 (\S+)", row.get("evidenceCheck") or "")
        if prior and row["status"] == "Success":
            reviews.append((prior[1], row["decision"]))
    formatted = [r for r in rows if r["status"] == "Success" and r.get("decision")]
    print(f"Model changed proposal {sum(a != b for a, b in reviews)}/{len(reviews)}; "
          f"format preserved {sum(r['formattedTarget'] == r['decision'] for r in formatted)}/{len(formatted)}")
    close_calls = [r for r in rows if "\n손패 경합 " in (r.get("evidenceCheck") or "")]
    if close_calls:
        print(f"Hand broke a close tie in {len(close_calls)} cases; "
              f"expected intent matched in {sum(r['pass'] for r in close_calls)}")
    if all("revealed" in row for row in rows):
        applied = [r for r in rows if r["card"] is not None]
        if any(r["card"] != r["revealed"] for r in applied):
            raise ValueError("Applied card differs from the committed board")
        exhausted = [r["id"] for r in rows if r["actual"] and not r["card"] and r["status"] == "Success"]
        directed = sum(bool(r["card"]) and r["pass"] and r["cardHit"] for r in positives)
        retries = sum(bool(r["rejectedCards"]) for r in rows)
        print(f"Correct directed reveal {directed}/100; attempts requiring a retry {retries}; "
              f"no matching reserve card {exhausted}")
    if show_misses:
        for r in rows:
            if r["pass"] and not (r["actual"] and "revealed" in r and not r["card"]):
                continue
            print(f"#{r['id']} {r['hole']} / {r['board']}  {r['ment']}\n"
                  f"  expected {r['expected']}, decision {r.get('decision')}, JSON {r.get('formattedTarget')}, "
                  f"applied {r['card']}, revealed {r.get('revealed')}, status {r['status']}\n"
                  f"  {(r.get('evidenceCheck') or '').replace(chr(10), ' | ')}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", type=Path, nargs="+")
    parser.add_argument("--misses", action="store_true")
    args = parser.parse_args()
    for file in args.files:
        review(file, args.misses)
