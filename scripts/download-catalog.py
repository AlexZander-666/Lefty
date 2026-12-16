"""Filter GitHub releases from stdin, or sync only gh-pages/downloads.json in Actions."""
import base64
import json
import os
import re
import sys
from datetime import datetime
from urllib.error import HTTPError
from urllib.request import Request, urlopen


def catalog(releases):
    if not isinstance(releases, list):
        raise ValueError("Expected an array of releases")
    rows = []
    for release in releases:
        tag = release["tag_name"]
        if release.get("draft") or release["prerelease"] is not False:
            continue
        if not re.fullmatch(r"(native-)?v?[0-9]+(?:\.[0-9]+){1,3}", tag):
            continue
        published = release["published_at"]
        if not published:
            continue
        datetime.strptime(published, "%Y-%m-%dT%H:%M:%SZ")
        assets = []
        for item in release["assets"]:
            name = item["name"]
            windows = tag.startswith("v") and name in (
                f"Lefty-{tag}-win-x64.zip", f"Lefty-{tag}-win-x64-lite.zip")
            mac = re.fullmatch(r"(?:Lefty|ZBW|Luobi)-(?:native-)?v?[0-9.]+-macos-universal\.zip", name)
            if item["state"] != "uploaded" or not (windows or mac):
                continue
            if not re.fullmatch(r"sha256:[0-9a-f]{64}", item.get("digest") or ""):
                continue
            if type(item["size"]) is not int or not 0 < item["size"] <= 2**30:
                continue
            assets.append({key: item[key] for key in ("name", "state", "size", "digest")})
        # Publish the two C# editions together. A Mac-only release is independent.
        for suffix in ("", "-lite"):
            if sum(a["name"] == f"Lefty-{tag}-win-x64{suffix}.zip" for a in assets) != 1:
                assets = [a for a in assets if a["name"].endswith("-macos-universal.zip")]
                break
        if assets:
            rows.append(dict(tag_name=tag, published_at=published, prerelease=False, assets=assets))
    rows.sort(key=lambda row: row["published_at"], reverse=True)
    return rows[:30]


def encode(value):
    return json.dumps(value, separators=(",", ":"), sort_keys=True).encode()


def api(path, method="GET", body=None):
    request = Request("https://api.github.com/repos/AlexZander-666/Lefty/" + path,
                      method=method, data=encode(body) if body is not None else None,
                      headers={"Authorization": "Bearer " + os.environ["GH_TOKEN"],
                               "Content-Type": "application/json",
                               "Accept": "application/vnd.github+json"})
    with urlopen(request, timeout=30) as response:
        return json.load(response)


def publish():
    branch = "gh-pages"
    path = "contents/downloads.json"
    rows = catalog(api("releases?per_page=100"))
    if not rows:
        raise ValueError("No verified releases. Check release metadata before replacing the catalog.")
    data = encode(rows) + b"\n"
    try:
        old = api(path + "?ref=" + branch)
    except HTTPError as error:
        if error.code != 404:
            raise
        old = None
    if not old or base64.b64decode(old["content"]) != data:
        change = dict(branch=branch, message="Sync Lefty release downloads",
                      content=base64.b64encode(data).decode())
        if old:
            change["sha"] = old["sha"]
        result = api(path, "PUT", change)
        print("Updated downloads.json at", result["commit"]["sha"])
    else:
        # Recover if a prior run wrote the catalog but failed to start Pages.
        build = api("pages/builds/latest")
        head = api("git/ref/heads/" + branch)["object"]["sha"]
        if build["commit"] == head and build["status"] in ("built", "building", "queued"):
            print("Catalog already current")
            return
    # GITHUB_TOKEN commits alone do not trigger branch-based Pages deployments.
    print("Pages build:", api("pages/builds", "POST")["status"])


if __name__ == "__main__":
    if len(sys.argv) == 1:
        print(encode(catalog(json.load(sys.stdin))).decode())
    elif sys.argv[1:] == ["--publish"] and os.environ.get("GITHUB_ACTIONS") == "true":
        publish()
    else:
        sys.exit("Use stdin locally or --publish in GitHub Actions")
