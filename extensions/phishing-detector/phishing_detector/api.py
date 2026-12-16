"""FastAPI-Microservice: POST /scan (multipart: file=@mail.eml), GET /health.

Start:  uvicorn phishing_detector.api:app --host 127.0.0.1 --port 8477
"""
from fastapi import FastAPI, File, UploadFile, HTTPException, Query

from .scanner import scan_bytes

app = FastAPI(title="MailCheckAI Phishing Detector", version="0.1.0")


@app.get("/health")
async def health():
    return {"status": "ok"}


@app.post("/scan")
async def scan(file: UploadFile = File(...), llm: bool = Query(True)):
    raw = await file.read()
    if len(raw) > 25 * 1024 * 1024:
        raise HTTPException(413, "Datei zu gross (>25MB)")
    try:
        result = scan_bytes(raw, use_llm=llm)
    except Exception as e:
        raise HTTPException(422, f"Scan fehlgeschlagen: {e}")
    return {"file": file.filename, **result.to_dict()}