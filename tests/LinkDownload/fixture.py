"""Optional Windows smoke test. Put yt-dlp, ffmpeg and ffprobe on PATH first."""
import functools
import http.server
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import time


class Handler(http.server.SimpleHTTPRequestHandler):
    def do_GET(self):
        if self.path == "/slow":
            time.sleep(15)
            return
        super().do_GET()


with tempfile.TemporaryDirectory() as folder:
    root = Path(folder)
    subprocess.run(["ffmpeg", "-loglevel", "error", "-f", "lavfi", "-i", "color=s=96x64",
                    "-f", "lavfi", "-i", "sine", "-t", "1", "-c:v", "mpeg4",
                    "-c:a", "aac", str(root / "video.mp4")], check=True)
    (root / "en.vtt").write_text("WEBVTT\n\n00:00:00.000 --> 00:00:00.800\nSample\n")
    (root / "index.html").write_text('<title>Fixture</title><video controls src="/video.mp4">'
                                     '<track kind="subtitles" srclang="en" src="/en.vtt"></video>')
    variants = []
    for width, height, bandwidth in [(640, 360, 450000), (1280, 720, 1600000)]:
        subprocess.run(["ffmpeg", "-loglevel", "error", "-f", "lavfi", "-i", f"color=s={width}x{height}",
                        "-f", "lavfi", "-i", "sine", "-t", "1", "-c:v", "libx264", "-preset", "ultrafast",
                        "-c:a", "aac", "-f", "hls", str(root / f"{height}.m3u8")], check=True)
        variants.append(f"#EXT-X-STREAM-INF:BANDWIDTH={bandwidth},RESOLUTION={width}x{height}\n{height}.m3u8\n")
    (root / "master.m3u8").write_text("#EXTM3U\n" + "".join(variants))
    (root / "high-only.m3u8").write_text("#EXTM3U\n" + variants[-1])
    with http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Handler, directory=folder)) as server:
        threading.Thread(target=server.serve_forever, daemon=True).start()
        subprocess.run([sys.argv[1] if len(sys.argv) > 1 else "dotnet", "run", "--project",
                        str(Path(__file__).parent), "--", "--fixture", str(server.server_port)], check=True)
        server.shutdown()
