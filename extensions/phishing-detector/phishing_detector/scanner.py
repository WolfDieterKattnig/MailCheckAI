"""Scan-Pipeline: parse → heuristics → (llm) → fuse. Identische Logik wie die C#-App."""
from .heuristics import scan_heuristics
from .llm import scan_llm
from .models import ParsedEmail, RiskCategory, ScanResult, parse_email


def fuse(heur_score: int, heur_findings, llm: dict | None) -> ScanResult:
    result = ScanResult()
    if llm:
        result.score = round(0.65 * llm["score"] + 0.35 * heur_score)
        if heur_score >= 60 and llm["score"] < heur_score:
            result.score = round(0.5 * result.score + 0.5 * heur_score)
        result.findings = list(llm["findings"])
        result.findings += [f for f in heur_findings
                            if not any(f.category == g.category and f.description[:30] == g.description[:30]
                                       for g in llm["findings"])]
        result.summary = llm["summary"]
        result.tips = llm["tips"]
        result.actions = llm["actions"]
        result.source = "ki+heuristik"
    else:
        result.score = heur_score
        result.findings = list(heur_findings)
        result.summary = (f"Heuristik-Analyse ergab {heur_score}/100." if heur_score >= 10
                          else "Heuristik-Analyse ergab keine aufgefalligen Muster.")
        result.source = "heuristik"

    result.score = max(0, min(100, result.score))
    result.risk_level = RiskCategory.from_score(result.score)
    return result


def _trusted_from_env() -> list[str]:
    import os
    return [d.strip() for d in os.environ.get("MAILCHECKAI_TRUSTED_DOMAINS", "").split(",") if d.strip()]


def scan_bytes(raw: bytes, use_llm: bool = True, trusted_domains: list[str] | None = None) -> ScanResult:
    mail = parse_email(raw)
    heur_score, heur_findings = scan_heuristics(mail, trusted_domains or _trusted_from_env())
    llm = scan_llm(mail) if use_llm else None
    return fuse(heur_score, heur_findings, llm)


def scan_file(path: str, use_llm: bool = True, trusted_domains: list[str] | None = None) -> ScanResult:
    with open(path, "rb") as f:
        return scan_bytes(f.read(), use_llm, trusted_domains)