"""Record and inspect only the executable's synthetic window."""
from pathlib import Path
import subprocess
import sys
import json

root = Path(__file__).resolve().parents[2]
exe = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else root / "artifacts/native/Lefty.exe"
p = subprocess.Popen([str(exe), "--record-fixture"], cwd=root, creationflags=subprocess.CREATE_NO_WINDOW)
assert p.wait(timeout=45) == 0
video = root / "artifacts/native" / f"region-{p.pid}.mp4"
streams = json.loads(subprocess.check_output([
    "ffprobe", "-v", "error", "-show_streams", "-of", "json", str(video)
]))["streams"]
assert len(streams) == 1 and streams[0]["codec_name"] == "h264"
v = streams[0]
assert (v["width"], v["height"], v["r_frame_rate"]) == (320, 182, "24/1")
data = subprocess.check_output(["ffmpeg", "-v", "error", "-i", str(video),
                                "-pix_fmt", "rgb24", "-f", "rawvideo", "-"])
stride = 320 * 182 * 3
assert len(data) == 24 * stride
dark = []
blue = max(data[2::3])
assert blue < 110, f"Outside selection: {blue}"
for i in range(24):
    frame = data[stride*i:stride*(i+1)]
    assert frame[(30*320+160)*3] - frame[(140*320+160)*3] > 120
    dark.append(frame[(140*320+160)*3+1])
assert max(dark) - min(dark) > 70
print(f"PASS WGC region decoded=320x182 x24 time=1s max_blue={blue} outside=255 motion={max(dark)-min(dark)}")
video.unlink()
