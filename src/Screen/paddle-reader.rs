// One request per process. Only image dimensions are supplied as arguments.
// Packed RGB goes in on stdin, recognized UTF-8 text comes back on stdout.
use simd_paddle_ocr_rs::image::{ImageView, PixelFormat};
use simd_paddle_ocr_rs::{ModelPreset, OcrModelSet, RunOptions};
use std::io::{Read, Write};

fn main() {
    if run().is_err() {
        std::process::exit(1);
    }
}

fn run() -> Result<(), Box<dyn std::error::Error>> {
    let mut args = std::env::args().skip(1);
    let w: usize = args.next().ok_or("width")?.parse()?;
    let h: usize = args.next().ok_or("height")?.parse()?;
    if !(1..=8192).contains(&w) || !(1..=8192).contains(&h) || w*h > 24_000_000 {
        return Err("size".into());
    }
    let models = std::env::current_exe()?.with_file_name("models");
    let mut pixels = vec![0u8; w*h*3];
    std::io::stdin().lock().read_exact(&mut pixels)?;
    let image = ImageView::new(&pixels, w, h, 0, PixelFormat::Rgb24)?;
    let models = OcrModelSet::from_directory(models, ModelPreset::ChineseV6Tiny, true)?;
    let plan = models.builder().build()?;
    let mut request = plan.request()?;
    let result = request.run(image, RunOptions::default())?;
    std::io::stdout().lock().write_all(result.text.as_bytes())?;
    Ok(())
}
