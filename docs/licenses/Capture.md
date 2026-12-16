# 截图组件与许可

本页保留 v1.3 的组件来源。当前 Windows 原生版见[媒体模块](../../native/media/README.md)。旧版使用 WPF 和 AppKit 实现前端。参考 [Snow Shot](https://github.com/mg-chao/snow-shot) 的功能分组及[分组件许可](https://github.com/mg-chao/snow-shot/blob/main/LICENSE.md)。没有移入其 GPL 应用、图标、构建脚本、图像处理库或 Rust FFI 层。

## Snow Draw Engine

Snow Draw Engine - Shared Rust drawing engine and C API.
Copyright (C) 2026 mg-chao

[Apache License, Version 2.0](Apache-2.0.txt) · [Upstream copyright](https://github.com/mg-chao/snow-draw-engine/blob/bc38fa1feb67396874147b498a226cf70aa71dce/COPYRIGHT)

Modified for Lefty in 2026. The spatial resampling and two-stage smoothing in `src/Luobi/SnowStroke.cs` are a C# adaptation of [stroke.rs](https://github.com/mg-chao/snow-draw-engine/blob/bc38fa1feb67396874147b498a226cf70aa71dce/crates/snow-draw-engine-core/src/stroke.rs). The implementation uses WPF points, fixed sampling parameters and bounded batches. No Qt runtime is included.

## ZXing.Net

[ZXing.Net 0.16.11](https://www.nuget.org/packages/ZXing.Net/0.16.11) by Michael Jahn and contributors, based on ZXing. Used as an unmodified .NET assembly for QR decoding. [Source](https://github.com/micjahn/ZXing.Net) · [Apache License, Version 2.0](Apache-2.0.txt).

## Optional OCR

[simd-paddle-ocr-rs](https://github.com/mg-chao/simd-paddle-ocr-rs/tree/3a9d9215c132d5a9f9a0232e7f8fec659e7dd5a3) is Apache-2.0. The optional local build adds Lefty's separate stdin reader. The build retains upstream LICENSE, NOTICE and licenses alongside the executable. [PP-OCRv6 Tiny model source](https://github.com/mg-chao/SimdPaddleOCR/tree/33ff8a81672452041d110e8ba52dcd2639e54228/models) is a separate dependency. Its original terms apply. Neither the engine nor the models are included in the default publish.

## Recording

See [NAudio.Wasapi and NAudio.Core copyright and MIT terms](https://github.com/AlexZander-666/Lefty/blob/v1.3/docs/recording.md) for the Windows capture libraries. FFmpeg is a separate program installed by the user. It is not included in Lefty.
