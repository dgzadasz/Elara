# Builds src/Elara/Languages/*.json and index.json from the tables in tools/i18n.
# usage: python tools/make_languages.py
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE / "i18n"))
from pt import PT, PT_PT_OVERRIDES  # noqa: E402
from core import CORE_KEYS, TABLE  # noqa: E402

OUT = HERE.parent / "src" / "Elara" / "Languages"
OUT.mkdir(parents=True, exist_ok=True)
for old in OUT.glob("*.json"):
    old.unlink()

full = {k: v for k, v in PT.items() if k == k.strip()}
total = len(full)
index = [{"code": "en", "name": "English", "english": "English", "rtl": False, "coverage": 100}]


def write(code, name, english, rtl, data):
    (OUT / f"{code}.json").write_text(json.dumps(data, ensure_ascii=False, indent=1, sort_keys=True), encoding="utf-8")
    coverage = min(100, round(len(data) * 100 / total))
    index.append({"code": code, "name": name, "english": english, "rtl": rtl, "coverage": coverage})


write("pt-BR", "Português (Brasil)", "Portuguese (Brazil)", False, full)
write("pt-PT", "Português (Portugal)", "Portuguese (Portugal)", False, {**full, **PT_PT_OVERRIDES})

for line in TABLE.strip().splitlines():
    parts = line.split("|")
    code, name, english, rtl, values = parts[0], parts[1], parts[2], parts[3] == "1", parts[4:]
    if len(values) != len(CORE_KEYS):
        raise SystemExit(f"{code}: {len(values)} values, expected {len(CORE_KEYS)}")
    data = dict(zip(CORE_KEYS, values))
    data["{0}  {1}"] = "{0}  {1}"
    data["{0} · {1}"] = "{0} · {1}"
    data["Automatic · {0}"] = data["Automatic"] + " · {0}"
    write(code, name, english, rtl, data)

(OUT / "index.json").write_text(json.dumps(index, ensure_ascii=False, indent=1), encoding="utf-8")
print(f"{len(index)} languages, {total} strings in the complete ones")
