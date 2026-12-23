"""Brings gameconfig.json and gameversion.json up to date when a new game version is out.

GAME_DATA_SOURCE is the base address of a public copy of both files. Only the values that change
with the game are taken, only when they are newer, and only if every address is the game's own CDN.
"""
import json
import os
import re
import sys
import urllib.request
from pathlib import Path

CDN = "https://cloud.nikke-kr.com/"
FIELDS = ("StaticDataMpk", "ResourceBaseURL", "GameMinVer", "GameMaxVer", "TargetVersion")


def version(text):
    match = re.search(r"(\d+)\.(\d+)\.(\d+)$", text)
    if not match:
        sys.exit(f"Unexpected version: {text[:80]!r}")
    return tuple(map(int, match.groups()))


def data_key(config):
    return version(config["TargetVersion"]), int(config["StaticDataMpk"]["Version"].rsplit("/", 1)[1])


def fetch(base, name):
    with urllib.request.urlopen(f"{base.rstrip('/')}/{name}", timeout=30) as response:
        return json.loads(response.read().decode("utf-8-sig"))


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, value):
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")


def main():
    base = os.environ.get("GAME_DATA_SOURCE", "")
    if not base:
        sys.exit("The GAME_DATA_SOURCE secret is not set.")
    folder = Path(sys.argv[1] if len(sys.argv) > 1 else "src/Phantom.Server")
    changed = ""

    path, found = folder / "gameconfig.json", fetch(base, "gameconfig.json")
    current = read(path)
    if data_key(found) > data_key(current):
        if not (found["StaticDataMpk"]["Url"].startswith(CDN) and found["ResourceBaseURL"].startswith(CDN)):
            sys.exit("The game data address is not the game's CDN.")
        current.update({field: found[field] for field in FIELDS})
        write(path, current)
        changed = found["TargetVersion"]

    path, found = folder / "gameversion.json", fetch(base, "gameversion.json")
    info, old = found["version_info"], read(path)["version_info"]
    if (version(info["version_name"]), int(info["build_id"])) > (version(old["version_name"]), int(old["build_id"])):
        # The launcher runs what it downloads: no address in the file may point anywhere else.
        text = json.dumps(found).replace("\\", "")
        if not all(repo["cdn_root"].startswith(CDN) for repo in json.loads(info["cos_repo_files"])) or \
                re.search(r"https?://(?!cloud\.nikke-kr\.com[/\"])", text):
            sys.exit("The game files address is not the game's CDN.")
        write(path, found)
        changed = changed or ".".join(map(str, version(info["version_name"])))

    print(f"Updated to {changed}" if changed else "Already up to date")
    if "GITHUB_OUTPUT" in os.environ:
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            output.write(f"version={changed}\n")


if __name__ == "__main__":
    main()
