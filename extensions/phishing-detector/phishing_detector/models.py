"""Phishing-Detection-Framework (Python) – Port der MailCheckAI-Engine.

Gleiches JSON-Schema wie die C#-App:
    score (0-100), risk_level (high|medium|low|none), findings[], tips[], actions[]
"""
from dataclasses import dataclass, field, asdict
from email import policy
from email.parser import BytesParser
from email.utils import getaddresses
from html.parser import HTMLParser
import re
from typing import Optional


class RiskCategory:
    HIGH = "high"
    MEDIUM = "medium"
    LOW = "low"
    NONE = "none"

    @staticmethod
    def from_score(score: int, high: int = 80, medium: int = 40, low: int = 10) -> str:
        if score >= high:
            return RiskCategory.HIGH
        if score >= medium:
            return RiskCategory.MEDIUM
        if score >= low:
            return RiskCategory.LOW
        return RiskCategory.NONE


@dataclass
class Finding:
    category: str
    description: str
    weight: int


@dataclass
class Attachment:
    filename: str
    content_type: str = ""
    size: int = 0
    dangerous: bool = False


@dataclass
class ParsedEmail:
    subject: str = "(kein Betreff)"
    sender: str = ""
    reply_to: str = ""
    to: str = ""
    date: str = ""
    message_id: str = ""
    body_text: str = ""
    links: list = field(default_factory=list)
    attachments: list = field(default_factory=list)
    headers: dict = field(default_factory=dict)


@dataclass
class ScanResult:
    score: int = 0
    risk_level: str = RiskCategory.NONE
    summary: str = ""
    source: str = "heuristics"
    findings: list = field(default_factory=list)
    tips: list = field(default_factory=list)
    actions: list = field(default_factory=list)

    def to_dict(self) -> dict:
        d = asdict(self)
        d["findings"] = [asdict(f) if isinstance(f, Finding) else f for f in self.findings]
        return d


# ---------------------------------------------------------------- Parser

DANGEROUS_EXTENSIONS = {
    ".exe", ".dll", ".scr", ".bat", ".cmd", ".com", ".pif", ".msi", ".vbs",
    ".vbe", ".js", ".jse", ".wsf", ".wsh", ".mshta", ".cpl", ".hta", ".jar",
    ".lnk", ".reg", ".ps1", ".iso", ".img", ".vhd", ".chm", ".one", ".url",
}


class _LinkExtractor(HTMLParser):
    def __init__(self):
        super().__init__()
        self.links = []

    def handle_starttag(self, tag, attrs):
        if tag == "a":
            for k, v in attrs:
                if k == "href" and v:
                    self.links.append(v)


def parse_email(raw: bytes) -> ParsedEmail:
    msg = BytesParser(policy=policy.default).parsebytes(raw)
    mail = ParsedEmail()

    mail.subject = msg.get("Subject", "(kein Betreff)") or "(kein Betreff)"
    mail.sender = msg.get("From", "")
    mail.reply_to = msg.get("Reply-To", "")
    mail.to = msg.get("To", "")
    mail.date = msg.get("Date", "")
    mail.message_id = msg.get("Message-ID", "")

    for k in msg.keys():
        mail.headers.setdefault(k.lower(), msg.get(k, ""))

    body = ""
    html = ""
    if msg.is_multipart():
        for part in msg.walk():
            ctype = part.get_content_type()
            if ctype == "text/plain" and part.get_content_disposition() != "attachment":
                body += part.get_content()
            elif ctype == "text/html" and not html:
                html = part.get_content()
    else:
        if msg.get_content_type() == "text/html":
            html = msg.get_content()
        else:
            body = msg.get_content()

    if html:
        extractor = _LinkExtractor()
        extractor.feed(html)
        text_only = re.sub(r"<[^>]+>", " ", html)
        if len(text_only) > len(body):
            body = re.sub(r"\s+", " ", text_only).strip()
        mail.links.extend(extractor.links)

    # Links aus reinem Text
    mail.links.extend(re.findall(r"https?://[^\s<>\"']+", body))
    # Duplikate entfernen, Reihenfolge halten
    mail.links = list(dict.fromkeys(l.rstrip(".,;") for l in mail.links))

    for part in msg.iter_attachments():
        fname = part.get_filename() or "unbenannt"
        ext = ("." + fname.rsplit(".", 1)[-1].lower()) if "." in fname else ""
        mail.attachments.append(Attachment(
            filename=fname,
            content_type=part.get_content_type(),
            size=len(part.get_payload(decode=True) or b""),
            dangerous=ext in DANGEROUS_EXTENSIONS,
        ))

    mail.body_text = body
    return mail


def extract_address(header: str) -> str:
    m = re.search(r"<([^>]+)>", header or "")
    if m:
        return m.group(1).strip()
    header = (header or "").strip()
    return header if "@" in header else ""


def host_of(url: str) -> str:
    m = re.match(r"https?://([^/?#]+)", url or "", re.IGNORECASE)
    if not m:
        return ""
    host = m.group(1).split("@")[-1].split(":")[0]
    return host.lower()