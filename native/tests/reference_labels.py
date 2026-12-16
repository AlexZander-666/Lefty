"""Compare names and keys to the supplied archive without starting WPF."""
from pathlib import Path
import hashlib
import re
import sys
import zipfile

root = Path(__file__).resolve().parents[2]
archive = Path(sys.argv[1])
assert hashlib.sha256(archive.read_bytes()).hexdigest() == "16a9f674e97bea2c21a6fd3d29791cde2af835fc0aaad73813c9ee99ade23600"
with zipfile.ZipFile(archive) as bundle:
    guide = bundle.read("Lefty-v1.3-win-x64/README.md").decode("utf-8-sig")
    dll = bundle.read("Lefty-v1.3-win-x64/Lefty.dll")
table = guide.split("## Windows 功能名对照")[1].split("## 快写与最近记录")[0]
expected = {}
for key, name in re.findall(r'^\| \x60([^\x60]+)\x60 \| (.+?) \|', table, re.M):
    expected[key] = ("小左", "Lefty") if name == "Lefty" else tuple(name.split(" · "))
assert len(expected) == 30
for zh, en in expected.values():
    assert (zh == "小左" or zh.encode("utf-16le") in dll) and en.encode("utf-16le") in dll, (zh, en)
header = (root / "native/app/settings.h").read_text("utf-8")
actual = {}
for mod, k, zh, en in re.findall(r'\{[A-Za-z]+,Scope::\w+,(ctrl|shifted)\|([^,]+),L"([^"]+)",L"([^"]+)"',header):
    key = ("Ctrl+Shift+" if mod == "shifted" else "Ctrl+") + ("Space" if k=="VK_SPACE" else k.strip("'"))
    assert key not in actual
    actual[key] = (zh, en)
assert actual.pop("Ctrl+Space") == ("来个活", "Random trick")
assert actual == expected, set(actual.items()) ^ set(expected.items())
print("PASS reference DLL + README: 30/30 hotkeys and bilingual names, character rename, plus Ctrl+Space")
