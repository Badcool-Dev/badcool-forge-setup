"""Check catalog/apps.json against Microsoft's winget index.

Usage:
  1. Download the index winget itself uses:
       curl -L -o source.msix https://cdn.winget.microsoft.com/cache/source.msix
  2. python3 -I tools/check_catalog.py source.msix catalog/apps.json

Prints every app whose winget ID is missing from the index, plus basic
structure problems. Exit code 0 = all good, 1 = problems found.
"""
import json
import sqlite3
import sys
import tempfile
import zipfile
from pathlib import Path

LICENCES = {"free", "personal-only", "paid", "depends"}
MODES = {"business", "personal"}


def winget_ids(msix_path):
    with tempfile.TemporaryDirectory() as tmp:
        with zipfile.ZipFile(msix_path) as z:
            z.extract("Public/index.db", tmp)
        db = Path(tmp) / "Public" / "index.db"
        con = sqlite3.connect("file:%s?mode=ro" % db, uri=True)
        try:
            return {row[0].lower() for row in con.execute("select id from ids")}
        finally:
            con.close()


def main():
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    ids = winget_ids(sys.argv[1])
    catalog = json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"))
    problems = []
    seen = set()
    for app in catalog["apps"]:
        name = app.get("id", "?")
        if name in seen:
            problems.append("%s: duplicate id" % name)
        seen.add(name)
        if app.get("winget", "").lower() not in ids:
            problems.append("%s: winget ID %r not in the index" % (name, app.get("winget")))
        if app.get("licence") not in LICENCES:
            problems.append("%s: unknown licence %r" % (name, app.get("licence")))
        if not set(app.get("modes", [])) or not set(app["modes"]) <= MODES:
            problems.append("%s: bad modes %r" % (name, app.get("modes")))
        if not set(app.get("recommended", [])) <= set(app.get("modes", [])):
            problems.append("%s: recommended for a mode it is not shown in" % name)
    for p in problems:
        print("PROBLEM", p)
    print("%d apps checked against %d winget packages, %d problem(s)" % (len(catalog["apps"]), len(ids), len(problems)))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
