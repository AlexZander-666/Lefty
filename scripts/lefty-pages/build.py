"""Build the Cloudflare Pages upload directory from a Lefty website checkout."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
from urllib.parse import quote


HERE = Path(__file__).resolve().parent
CHUNK = 20 * 1024 * 1024
CNB = "https://cnb.cool/lefty-downloads/lefty/-/releases/download/"
PUBLIC = set("html css js mjs json svg jpg jpeg png webp avif gif ico vtt srt mp4 webm ogg mp3 wav woff woff2 ttf otf txt xml webmanifest wasm".split())
MEDIA = {".mp4": "video/mp4", ".webm": "video/webm"}

REFRESH = r"""  async function refreshRelease() {
    try {
      const r = await fetch('/downloads.json',{cache:'no-store',signal:AbortSignal.timeout(12000)});
      if (!r.ok) return;
      const next = catalog(await r.json());
      const previousMac = files.mac?.tag;
      if (next.win && next.lite) {
        files.win = next.win;
        files.lite = next.lite;
        files.source = next.source;
      }
      if (next.mac) files.mac = next.mac;
      showPackages(files);
      for (const node of all('[data-en]')) {
        if (node.children.length || !/(Mac |C# v)\d+\.\d+/.test(node.dataset.en)) continue;
        const update = s => s.replace(/Mac \d+(?:\.\d+){1,3}/g, old => files.mac ? 'Mac '+files.mac.tag.slice(1) : old)
          .replace(/C# v\d+(?:\.\d+){1,3}/g, old => files.win ? 'C# '+files.win.tag : old);
        node.dataset.en = update(node.dataset.en);
        node.dataset.zh = update(node.dataset.zh || node.textContent);
        node.textContent = t(node.dataset.zh,node.dataset.en);
      }
      const notes = previousMac && $('a[href$="/releases/tag/'+previousMac+'"]');
      if (notes && files.mac) notes.href = github + '/releases/tag/' + files.mac.tag;
    } catch { /* Keep embedded downloads if the mirror check is unavailable. */ }
  }"""


def adapt_app(text):
    def replace_once(pattern, replacement):
        nonlocal text
        text, count = re.subn(pattern, lambda _: replacement, text, flags=re.MULTILINE)
        if count != 1:
            raise ValueError("Check Lefty download integration before deploying: " + pattern)

    replace_once(r"^  const packageUrl\s*=\s*file\s*=>[^;]+;",
                 "  const packageUrl = file => '" + CNB + "' + file.tag + '/' + file.name;")
    replace_once(r"^  async function refreshRelease\(\)\s*\{[\s\S]*?^  \}", REFRESH)
    replace_once(r"location\.assign\(file\.url\)", "location.assign(packageUrl(file))")
    text = text.replace("已请求从 GitHub 下载", "已请求从 CNB 下载").replace("GitHub download requested", "CNB download requested")
    return text


def split_video(src, dest):
    digest = hashlib.sha256()
    offsets = []
    with src.open("rb") as reader:
        while data := reader.read(CHUNK):
            digest.update(data)
            name = "chunks/" + hashlib.sha256(data).hexdigest() + ".bin"
            target = dest / name
            target.parent.mkdir(exist_ok=True)
            target.write_bytes(data)
            offsets.append("/" + name)
    return dict(size=src.stat().st_size, digest=digest.hexdigest(), parts=offsets,
                chunk=CHUNK, mime=MEDIA[src.suffix.lower()])


def build(src, dest):
    if not (src / "index.html").is_file() or not (src / "app.js").is_file():
        raise ValueError("Expected the website root with index.html and app.js")
    if dest.is_relative_to(src) or (dest.exists() and any(dest.iterdir())):
        raise ValueError("Use a fresh output directory outside the input site")
    dest.mkdir(parents=True, exist_ok=True)
    media = {}
    versions = {}
    for path in sorted(src.rglob("*")):
        rel = path.relative_to(src)
        name = rel.as_posix()
        suffix = path.suffix.lower()
        if (any(p.startswith(".") or p == "node_modules" for p in rel.parts)
                or name in {"_worker.js", "_routes.json", "_sync.json", "downloads.json"}
                or suffix[1:] not in PUBLIC or not path.is_file()):
            continue
        if path.is_symlink() or not path.resolve().is_relative_to(src):
            raise ValueError("Refusing to publish a linked file: " + name)
        if path.stat().st_size > CHUNK:
            if suffix not in MEDIA:
                raise ValueError("Oversize static file: " + name)
            key = "/" + quote(name)
            media[key] = split_video(path, dest)
            versions[name] = media[key]["digest"][:16]
            continue
        target = dest / rel
        target.parent.mkdir(exist_ok=True, parents=True)
        if name == "app.js":
            target.write_text(adapt_app(path.read_text(encoding="utf-8")), encoding="utf-8")
        else:
            shutil.copyfile(path, target)
        if suffix in {".css", ".js", ".vtt", ".mp4", ".webm"}:
            versions[name] = hashlib.sha256(target.read_bytes()).hexdigest()[:16]

    index = dest / "index.html"
    html = index.read_text(encoding="utf-8")
    html = html.replace("https://github.com/AlexZander-666/Lefty/releases/download/", CNB)
    html = html.replace("C# 两版均从 GitHub 直下。", "C# 两版均从 CNB 下载。")
    html = html.replace("Both C# editions download directly from GitHub.", "Both C# editions download from CNB.")
    for name, version in versions.items():
        pattern = r'''((?:src|href)=["'](?:\./|/)?''' + re.escape(name) + r''')(?:\?v=[\w.-]+)?(?=["'])'''
        html = re.sub(pattern, lambda m: m[1] + "?v=" + version, html)
    index.write_text(html, encoding="utf-8")

    catalog = (HERE / "catalog.js").read_text(encoding="utf-8")
    if catalog.count("export default {") != 1:
        raise ValueError("Missing catalog handler")
    worker = catalog.replace("export default {", "const catalogHandler = {")
    worker += "\nconst mediaFiles = " + json.dumps(media) + ";\n" + (HERE / "video.js").read_text(encoding="utf-8")
    (dest / "_worker.js").write_text(worker, encoding="utf-8")
    routes = dict(version=1, include=["/downloads.json", *media], exclude=[])
    (dest / "_routes.json").write_text(json.dumps(routes), encoding="utf-8")
    sync = dict(sha=os.environ.get("GITHUB_SHA", "local"), videos={p: m["digest"] for p, m in media.items()})
    (dest / "_sync.json").write_text(json.dumps(sync), encoding="utf-8")


if __name__ == "__main__":
    build(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())
