"""CLI: phishscan datei.eml [weitere.eml ...] [--no-llm] [--json]"""
import argparse
import json
import sys

from .scanner import scan_file

ICONS = {"high": "[ROTER BEREICH]", "medium": "[ORANGE]", "low": "[GELB]", "none": "[GRÜN]"}


def main(argv=None):
    p = argparse.ArgumentParser(prog="phishscan", description="MailCheckAI Phishing-Scanner")
    p.add_argument("files", nargs="+", help=".eml/.msg-Dateien")
    p.add_argument("--no-llm", action="store_true", help="Nur Heuristik (offline)")
    p.add_argument("--json", action="store_true", help="JSON-Ausgabe ( für Pipelines)")
    args = p.parse_args(argv)

    exit_code = 0
    results = []
    for path in args.files:
        r = scan_file(path, use_llm=not args.no_llm)
        results.append({"file": path, **r.to_dict()})
        if r.risk_level in ("high", "medium"):
            exit_code = 1  # für CI-Gates / Simulations-Kampagnen

        if not args.json:
            print(f"\n=== {path} ===")
            print(f"Score     : {r.score}/100  {ICONS.get(r.risk_level, '')}")
            print(f"Quelle    : {r.source}")
            print(f"Zusammenfassung: {r.summary}")
            for f in r.findings:
                print(f"  - [{f.category}] (+{f.weight}) {f.description}")
            for t in r.tips:
                print(f"  TIP: {t}")
            for a in r.actions:
                print(f"  AKTION: {a}")

    if args.json:
        print(json.dumps(results if len(results) > 1 else results[0], ensure_ascii=False, indent=2))
    return exit_code


if __name__ == "__main__":
    sys.exit(main())