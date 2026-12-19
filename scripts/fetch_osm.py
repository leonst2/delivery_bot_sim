#!/usr/bin/env python3
"""Fetches an OpenStreetMap snapshot for a city area from the Overpass API.

Usage: scripts/fetch_osm.py Assets/City/Osm/augsburg

The area folder holds area.json (bbox, origin, query file name) and the query template with a {{bbox}} placeholder
(south,west,north,east). The result is written to snapshot.osm.json in the same folder with sorted elements and stable
formatting (one element per line), so a re-fetch of unchanged OSM data gives an identical file and diffs stay readable.
The query ends with `out body; >; out skel qt;`, so a node that is both a result and a member of a way or relation is
printed twice (once with tags, once bare). The script merges such duplicates per (type, id) and keeps the fullest copy.
Python 3 standard library only. Data (c) OpenStreetMap contributors, ODbL 1.0.
"""
import json
import sys
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

OVERPASS_URL = "https://overpass-api.de/api/interpreter"
USER_AGENT = "delivery-bot-sim-osm-fetch"
TIMEOUT_S = 300
TYPE_ORDER = {"node": 0, "way": 1, "relation": 2}


def fail(message):
    print(f"error: {message}", file=sys.stderr)
    sys.exit(1)


def load_area(folder):
    path = folder / "area.json"
    try:
        area = json.loads(path.read_text(encoding="utf-8"))
        bbox = area["bbox"]
        bbox_text = ",".join(repr(float(bbox[k])) for k in ("south", "west", "north", "east"))
        query = (folder / area["query"]).read_text(encoding="utf-8")
    except OSError as e:
        fail(f"cannot read {e.filename}: {e.strerror}")
    except (ValueError, KeyError, TypeError) as e:
        fail(f"invalid area.json ({path}): {e!r}")
    if "{{bbox}}" not in query:
        fail(f"query template {area['query']} has no {{{{bbox}}}} placeholder")
    return query.replace("{{bbox}}", bbox_text)


def fetch(query):
    request = urllib.request.Request(
        OVERPASS_URL,
        data=urllib.parse.urlencode({"data": query}).encode("utf-8"),
        headers={"User-Agent": USER_AGENT},
    )
    try:
        with urllib.request.urlopen(request, timeout=TIMEOUT_S) as response:
            body = response.read()
    except urllib.error.HTTPError as e:
        detail = e.read().decode("utf-8", "replace")[:300]
        fail(f"Overpass answered HTTP {e.code} {e.reason}: {detail}")
    except (urllib.error.URLError, TimeoutError) as e:
        fail(f"cannot reach Overpass ({OVERPASS_URL}): {e}")
    try:
        data = json.loads(body)
    except ValueError as e:
        fail(f"Overpass did not return valid JSON: {e}")
    if "elements" not in data:
        fail("Overpass response has no 'elements'")
    if data.get("remark"):
        fail(f"Overpass reported a problem: {data['remark']}")
    return data


def dedupe(elements):
    """Sorts by (type, id) and keeps one element per key: the copy with the most fields, then tags, then the
    shortest-JSON-first tie-break by its serialisation, so the result does not depend on the input order."""
    def richness(e):
        return (len(e), len(e.get("tags", {})), json.dumps(e, sort_keys=True))

    best = {}
    for e in elements:
        key = (TYPE_ORDER[e["type"]], e["id"])
        if key not in best or richness(e) > richness(best[key]):
            best[key] = e
    return [best[k] for k in sorted(best)]


def write_snapshot(path, data):
    elements = dedupe(data["elements"])
    head = {k: data[k] for k in ("version", "generator", "osm3s") if k in data}
    lines = [json.dumps(e, ensure_ascii=False, separators=(",", ":")) for e in elements]
    head_text = json.dumps(head, ensure_ascii=False, indent=2)[:-2]  # drop the closing "\n}"
    text = head_text + ',\n  "elements": [\n' + ",\n".join("    " + l for l in lines) + "\n  ]\n}\n"
    path.write_text(text, encoding="utf-8", newline="\n")
    return len(elements)


def main():
    if len(sys.argv) != 2:
        fail("usage: scripts/fetch_osm.py <area folder>, for example Assets/City/Osm/augsburg")
    folder = Path(sys.argv[1])
    if not folder.is_dir():
        fail(f"{folder} is not a folder")
    data = fetch(load_area(folder))
    count = write_snapshot(folder / "snapshot.osm.json", data)
    stamp = data.get("osm3s", {}).get("timestamp_osm_base", "unknown")
    print(f"wrote {folder / 'snapshot.osm.json'}: {count} elements, OSM base {stamp}")


if __name__ == "__main__":
    main()
