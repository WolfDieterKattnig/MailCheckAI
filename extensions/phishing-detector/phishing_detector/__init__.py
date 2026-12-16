"""MailCheckAI Phishing-Detection-Framework (Python)."""
from .models import ScanResult, RiskCategory, parse_email
from .scanner import scan_bytes, scan_file, fuse

__version__ = "0.1.0"
__all__ = ["ScanResult", "RiskCategory", "parse_email", "scan_bytes", "scan_file", "fuse"]