"""Builds src/Elara/Wallpapers/catalog.json from Wikimedia Commons.

Only Featured and Quality images are used: real photographs reviewed by the Commons community,
with a free license and no watermarks. Every entry keeps the author, the license and the page
it came from, and ELARA shows that credit next to the picture.

    python tools/make_wallpaper_catalog.py
"""
import html
import json
import re
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

API = "https://commons.wikimedia.org/w/api.php"
UA = "ElaraCatalogBuilder/1.0 (https://github.com/dgzadasz/Elara)"
OUT = Path(__file__).resolve().parents[1] / "src" / "Elara" / "Wallpapers" / "catalog.json"
PER_CATEGORY = 14
# reviewed by hand: real photos, but not wallpapers (vehicles, people, festivals, objects)
EXCLUDE = ['c106067621', 'c29504769', 'c35167947', 'c36067814', 'c36808886', 'c40218580', 'c51051695', 'c52410889', 'c70044680', 'c71803301', 'c76088475', 'c76088477', 'c80220772']
FREE = re.compile(r"^(CC0|Public domain|PD.*|CC BY(-SA)? [1-4]\.0.*|CC BY(-SA)? 2\.5.*|FAL)$", re.I)
AVOID = re.compile(r"diagram|planets|chart|explosion|nuclear|bomb|ruins|Bundesarchiv|women|woman|\bmen\b|cafe|motel|train|railway|rail|locomotive|bahn|BDe|tram|station|bus\b|truck|\bcar\b|ship|ferry|aircraft|airport|attack|war|military|soldier|portrait|people|dance|performed|church interior|logo|map|diagram|oil spill|\bnude\b|funeral|grave|crash|fire", re.I)

CATEGORIES = [
    ("Minimal", ['incategory:"Featured_pictures_of_landscapes" snow filew:>2500',
                 'minimalist incategory:"Quality_images" filew:>2500',
                 'incategory:"Featured_pictures_of_landscapes" desert filew:>2500']),
    ("Architecture", ['incategory:"Featured_pictures_of_architecture" filew:>2500']),
    ("Nature", ['incategory:"Featured_pictures_of_nature" filew:>2500',
                'incategory:"Featured_pictures_of_plants" filew:>2500']),
    ("Landscapes", ['incategory:"Featured_pictures_of_landscapes" filew:>2500']),
    ("City at night", ['incategory:"Featured_night_photography" filew:>2500',
                       'incategory:"Featured_pictures_of_cityscapes" night filew:>2500']),
    ("Cityscapes", ['incategory:"Featured_pictures_of_cityscapes" filew:>2500']),
    ("Monochrome", ['"black and white" landscape incategory:"Quality_images" filew:>2500',
                    '"black and white" nature incategory:"Quality_images" filew:>2500']),
    ("Dark", ['incategory:"Featured_night_photography" stars filew:>2500',
              'night sky incategory:"Quality_images" filew:>2500',
              'incategory:"Featured_night_photography" milky filew:>2500']),
    ("Space", ['incategory:"Featured_pictures_taken_from_satellites" filew:>2000',
               'milky way incategory:"Quality_images" filew:>2500',
               'nebula incategory:"Featured_pictures_of_astronomy" filew:>2000']),
    ("Textures", ['texture incategory:"Quality_images" filew:>2500']),
    ("Abstract", ['abstract incategory:"Quality_images" filew:>2500',
                  'pattern incategory:"Quality_images" filew:>2500',
                  'long exposure incategory:"Quality_images" filew:>2500']),
    ("Water", ['incategory:"Featured_pictures_of_landscapes" lake filew:>2500',
               'incategory:"Featured_pictures_of_landscapes" sea filew:>2500']),
]


def query(search):
    params = {
        "action": "query", "format": "json", "generator": "search", "gsrnamespace": "6",
        "gsrlimit": "50", "gsrsearch": search, "prop": "imageinfo",
        "iiprop": "url|size|mime|extmetadata", "iiurlwidth": "640",
        "iiextmetadatafilter": "LicenseShortName|LicenseUrl|Artist|ObjectName",
    }
    req = urllib.request.Request(API + "?" + urllib.parse.urlencode(params), headers={"User-Agent": UA})
    for attempt in range(4):
        with urllib.request.urlopen(req, timeout=40) as r:
            data = json.load(r)
        if "error" not in data and ("query" in data or "batchcomplete" in data):
            return list(data.get("query", {}).get("pages", {}).values())
        time.sleep(3 * (attempt + 1))   # throttled: back off and retry
    return []


def clean(value):
    value = re.sub(r"<[^>]+>", "", value or "")
    value = html.unescape(value).strip()
    return re.sub(r"\s+", " ", value)


def title_of(page, meta):
    name = clean(meta.get("ObjectName", {}).get("value", ""))
    if not name:
        name = page["title"][5:].rsplit(".", 1)[0]
    name = re.sub(r"[_]+", " ", name)
    name = re.sub(r"\s*\((?:[^)]*\d{3,}[^)]*)\)\s*", " ", name)   # drop "(DSC_1234)" style suffixes
    return name.strip()[:80]


def main():
    seen = set()
    items = []
    for category, searches in CATEGORIES:
        picked = []
        for s in searches:
            if len(picked) >= PER_CATEGORY:
                break
            try:
                pages = query(s)
            except Exception as e:  # one failing search is not fatal
                print(f"  {category}: {s!r} failed: {e}", file=sys.stderr)
                continue
            pages.sort(key=lambda p: p["title"])
            for p in pages:
                info = p["imageinfo"][0]
                meta = info.get("extmetadata", {})
                w, h = info["width"], info["height"]
                lic = clean(meta.get("LicenseShortName", {}).get("value", ""))
                author = clean(meta.get("Artist", {}).get("value", ""))
                if p["title"] in seen or info["mime"] != "image/jpeg" or f"c{p['pageid']}" in EXCLUDE:
                    continue
                if not (1.3 <= w / h <= 2.1) or w < 2000:
                    continue
                if not FREE.match(lic) or AVOID.search(p["title"]) or not author:
                    continue
                seen.add(p["title"])
                full_w = min(w, 3840)
                thumb = info["thumburl"]
                full = re.sub(r"/\d+px-", f"/{full_w}px-", thumb) if full_w < w else info["url"]
                picked.append({
                    "id": f"c{p['pageid']}",
                    "title": title_of(p, meta),
                    "category": category,
                    "author": author[:80],
                    "license": lic,
                    "licenseUrl": meta.get("LicenseUrl", {}).get("value", ""),
                    "source": info["descriptionurl"],
                    "thumb": thumb,
                    "full": full,
                    "width": full_w,
                    "height": round(h * full_w / w),
                })
                if len(picked) >= PER_CATEGORY:
                    break
            time.sleep(2)
        print(f"{category:14} {len(picked)}")
        items.extend(picked)

    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps({
        "source": "Wikimedia Commons (Featured and Quality images)",
        "generated": time.strftime("%Y-%m-%d"),
        "items": items,
    }, ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"{len(items)} wallpapers -> {OUT}")


if __name__ == "__main__":
    main()
