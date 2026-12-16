"""Independent frame/deadline checks using Pillow, after run.ps1."""

from pathlib import Path
import subprocess

from PIL import Image


def check(path: Path) -> None:
    with Image.open(path) as movie:
        assert movie.size == (319, 181)
        assert movie.n_frames == 12
        assert movie.info.get("loop") == 0
        times = []
        greens = []
        for index in range(movie.n_frames):
            movie.seek(index)
            frame = movie.convert("RGB")
            top, bottom = frame.getpixel((160, 30)), frame.getpixel((160, 140))
            assert frame.getextrema()[2][1] < 110, (path.suffix, index, "outside selection")
            assert top[0] - bottom[0] > 120, (path.suffix, index, top, bottom)
            greens.append(top[1])
            times.append(movie.info["duration"])
        assert abs(sum(times) - 1000) <= 1
        assert max(times) <= 90 and min(times) >= 80
        assert greens[-1] - greens[0] > 150
        print(f"{path.suffix}: {len(times)} frames, {sum(times):.2f} ms, upright, looped")


def main() -> None:
    out = Path(__file__).resolve().parents[3] / "artifacts" / "media"
    proc = subprocess.Popen(
        [str(out / "check.exe"), "--fixtures"],
        cwd=out, creationflags=subprocess.CREATE_NO_WINDOW
    )
    if proc.wait(timeout=90):
        raise RuntimeError("Native media checks failed")
    formats = ["gif", "apng"]
    if (out / "WebP" / "LeftyWebP.dll").is_file():
        formats.append("webp")
    for ext in formats:
        path = out / f"sample-{proc.pid}.{ext}"
        check(path)
        path.unlink()


if __name__ == "__main__":
    main()
