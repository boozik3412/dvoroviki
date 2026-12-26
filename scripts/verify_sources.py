"""Read official public pages and retain minimal provenance, not full articles."""
from __future__ import annotations
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
import hashlib
from html import unescape
import json
from pathlib import Path
import re
import urllib.request
ROOT=Path(__file__).resolve().parents[1]


def verify(source: dict) -> dict:
    result={"id":source["id"],"url":source["url"],"checked_at":datetime.now(timezone.utc).isoformat()}
    try:
        request=urllib.request.Request(source["url"],headers={"User-Agent":"Mozilla/5.0"})
        with urllib.request.urlopen(request,timeout=25) as response:
            body=response.read()
            result["http_status"]=response.status
            result["resolved_url"]=response.geturl()
        raw=body.decode("utf-8",errors="replace")
        clean=re.sub(r"<script\b[^>]*>.*?</script>"," ",raw,flags=re.S|re.I)
        clean=re.sub(r"<style\b[^>]*>.*?</style>"," ",clean,flags=re.S|re.I)
        clean=re.sub(r"\s+"," ",unescape(re.sub(r"<[^>]+>"," ",clean)))
        result["sha256"]=hashlib.sha256(body).hexdigest()
        result["bytes"]=len(body)
        term=source["expected_term"]
        at=clean.lower().find(term.lower())
        if at<0:
            at=raw.lower().find(term.lower())
            result["term_in_html_only"]=at>=0
        result["expected_term_present"]=at>=0
        result["status"]="checked" if at>=0 else "term_not_found"
        result["note"]="HTTP/ключевая фраза проверены; семантический вывод и ограничения записаны в sources.json."
    except Exception as exc:
        result["status"]="unavailable"
        result["error"]=type(exc).__name__+": "+str(exc)[:200]
    return result


def main() -> int:
    sources=json.loads((ROOT/"data/sources.json").read_text(encoding="utf-8"))
    with ThreadPoolExecutor(max_workers=4) as pool:
        results=list(pool.map(verify,sources))
    report={"checked_at":datetime.now(timezone.utc).isoformat(),"scope":"public_official_documentation_only","sources":results}
    (ROOT/"reports").mkdir(exist_ok=True)
    (ROOT/"reports/source_checks.json").write_text(json.dumps(report,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    for row in results:
        print(row["id"]+": "+row["status"])
    return 0 if all(r["status"]=="checked" for r in results) else 1


if __name__=="__main__":
    raise SystemExit(main())

