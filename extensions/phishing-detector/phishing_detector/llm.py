"""LLM-Analyse über OpenAI-kompatiblen Endpoints (如 die C#-App)."""
import json
import os
import re
from typing import Optional

from .models import Finding, ParsedEmail

SYSTEM_PROMPT = """Du bist ein E-Mail-Sicherheitsexperte (Phishing/Malware/Spam-Analyse) für eine deutsche IT-Abteilung.
Bewerte das Bedrohungsrisiko auf einer Skala 0-100:
0-9=sicher, 10-39=gering, 40-79=mittel, 80-100=hoch.
WICHTige Kalibrierung gegen Falsch-Positive: Fehlende SPF/DKIM/DMARC-Header allein sind
KEIN Risiko-Indiz und erhoeHEN den Score nicht über 9, wenn kein weiterer harter Indiz
(Tarn-Domain, IP-Link, Credenz-/Zahlungsansaetze, gefährlicher Dateityp, fremde
Reply-To-Domaene) vorliegt. Normaler Geschaeftsverkehr ist KEIN Risiko. Ohne Indiz: 0-9.
Antworte AUSSCHLIESSLICH mit validem JSON:
{"score": int, "risk_level": "high"|"medium"|"low"|"none", "summary": "...",
 "findings": [{"category": "...", "description": "...", "weight": int}],
 "tips": ["..."], "actions": ["..."]}"""


def build_prompt(mail: ParsedEmail) -> str:
    parts = [
        "=== E-MAIL METADATEN ===",
        f"Von: {mail.sender}",
        f"Reply-To: {mail.reply_to}" if mail.reply_to else "",
        f"An: {mail.to}",
        f"Datum: {mail.date}",
        f"Betreff: {mail.subject}",
        "=== WICHTIGE HEADER ===",
    ]
    for h in ("authentication-results", "x-spam-status", "return-path", "x-mailer"):
        if mail.headers.get(h):
            parts.append(f"{h}: {mail.headers[h][:300]}")
    if mail.attachments:
        parts.append("=== ANHAENGE ===")
        parts += [f"- {a.filename} ({a.content_type}, {a.size} bytes){' [GEFÄHRLICH]' if a.dangerous else ''}" for a in mail.attachments]
    if mail.links:
        parts.append("=== LINKS ===")
        parts += ["- " + l[:200] for l in mail.links[:20]]
    parts.append("=== TEXT (gekuerzt) ===")
    parts.append((mail.body_text or "")[:4000])
    return "\n".join(p for p in parts if p)


def normalize_endpoint(endpoint: str) -> str:
    """Basis-URLs wie http://127.0.0.1/v1 zu .../chat/completions ergaenzen."""
    from urllib.parse import urlsplit, urlunsplit
    if not endpoint:
        return endpoint
    try:
        parts = urlsplit(endpoint)
    except ValueError:
        return endpoint
    path = parts.path.rstrip("/")
    if path.lower().endswith("/chat/completions"):
        return endpoint
    suffix = "chat/completions" if path.lower().endswith("/v1") else "v1/chat/completions"
    return urlunsplit((parts.scheme, parts.netloc, path + "/" + suffix, parts.query, parts.fragment))


def _is_loopback(host: str) -> bool:
    h = (host or "").strip().lower().strip("[]")
    return h == "localhost" or h == "::1" or h.startswith("127.")


def scan_llm(mail: ParsedEmail, endpoint: Optional[str] = None, api_key: Optional[str] = None,
             model: Optional[str] = None, timeout: int = 90) -> Optional[dict]:
    """Liefert dict mit score/risk_level/summary/findings/tips/actions oder None."""
    endpoint = endpoint or os.environ.get("MAILCHECKAI_LLM_ENDPOINT", "https://api.openai.com/v1/chat/completions")
    api_key = api_key or os.environ.get("MAILCHECKAI_LLM_API_KEY", "")
    model = model or os.environ.get("MAILCHECKAI_LLM_MODEL", "gpt-4o-mini")
    if not api_key:
        return None
    try:
        import httpx
    except ImportError:
        return None

    endpoint = normalize_endpoint(endpoint)
    from urllib.parse import urlsplit
    client = httpx.Client(trust_env=not _is_loopback(urlsplit(endpoint).hostname))

    payload = {
        "model": model,
        "temperature": 0.1,
        "response_format": {"type": "json_object"},
        "messages": [
            {"role": "system", "content": SYSTEM_PROMPT},
            {"role": "user", "content": build_prompt(mail)},
        ],
    }
    try:
        resp = client.post(endpoint, json=payload,
                           headers={"Authorization": f"Bearer {api_key}"}, timeout=timeout)
        resp.raise_for_status()
        content = resp.json()["choices"][0]["message"]["content"].strip()
        content = re.sub(r"^```(?:json)?|```$", "", content, flags=re.MULTILINE).strip()
        data = json.loads(content)
        return {
            "score": max(0, min(100, int(data.get("score", 0)))),
            "risk_level": data.get("risk_level", ""),
            "summary": data.get("summary", ""),
            "findings": [Finding(f.get("category", "Sonstiges"), f.get("description", ""),
                                 max(0, min(40, int(f.get("weight", 0)))))
                         for f in data.get("findings", [])],
            "tips": data.get("tips", []) or [],
            "actions": data.get("actions", []) or [],
        }
    except Exception:
        return None