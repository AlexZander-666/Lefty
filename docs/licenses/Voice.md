# 纸波纹 1.3 可选语音组件 · Optional voice packs

普通输入、取词、截图均无需语音包。通过应用下载或导入下表所列原始文件，不要改名、解压或混用不同版本。安装一份对应平台的引擎和所需模型即可。下载只向 GitHub 或 Hugging Face 及其文件分发服务请求安装文件，录音不会随请求发送。

Choose the engine for your platform and one or more model files. Import the original archive without unpacking it. Zephyr verifies the file size and SHA-256 at installation and before recognition. Audio is sent to a disposable local process through a pipe.

| 组件 | 原始文件 | 字节数 |
| --- | --- | ---: |
| Qwen3-ASR 0.6B Q4 | [qwen3-asr-0.6b-q4_k.gguf](https://huggingface.co/cstr/qwen3-asr-0.6b-GGUF/resolve/9583ae4cc0f74c1d1fa0e82f85657dbf876deb30/qwen3-asr-0.6b-q4_k.gguf) | 669367968 |
| Transcribe 2 Nano Q5 | [cohere-transcribe-2-nano-q5_k.gguf](https://huggingface.co/cstr/cohere-transcribe-2.0-nano-GGUF/resolve/e6ea048e799a67d0d41085ccb48d72f34a6aaecb/cohere-transcribe-2-nano-q5_k.gguf) | 338856000 |
| Transcribe 2 Nano Q8 | [cohere-transcribe-2-nano-q8_0.gguf](https://huggingface.co/cstr/cohere-transcribe-2.0-nano-GGUF/resolve/e6ea048e799a67d0d41085ccb48d72f34a6aaecb/cohere-transcribe-2-nano-q8_0.gguf) | 504498240 |
| Transcribe 2 2B Q4 | [cohere-transcribe-2-q4_k.gguf](https://huggingface.co/cstr/cohere-transcribe-2.0-GGUF/resolve/22225efed010d41d55c7b6e188111088fab07be4/cohere-transcribe-2-q4_k.gguf) | 1251917792 |
| Windows x64 AVX2/FMA | [crispasr-windows-x86_64-cpu.zip](https://github.com/CrispStrobe/CrispASR/releases/download/v0.8.60/crispasr-windows-x86_64-cpu.zip) | 10014052 |
| Windows x64 legacy | [crispasr-windows-x86_64-cpu-legacy.zip](https://github.com/CrispStrobe/CrispASR/releases/download/v0.8.60/crispasr-windows-x86_64-cpu-legacy.zip) | 9424919 |
| Apple Silicon | [crispasr-macos-arm64.tar.gz](https://github.com/CrispStrobe/CrispASR/releases/download/v0.8.60/crispasr-macos-arm64.tar.gz) | 19385104 |
| Intel Mac | [crispasr-macos-x86_64.tar.gz](https://github.com/CrispStrobe/CrispASR/releases/download/v0.8.59/crispasr-macos-x86_64.tar.gz) | 19949933 |

## 上游许可与来源

- [CrispASR](https://github.com/CrispStrobe/CrispASR) 是基于 ggml 的原生推理引擎，主体采用 [MIT 许可](https://github.com/CrispStrobe/CrispASR/blob/v0.8.60/LICENSE)。Windows 和 Apple Silicon 固定 v0.8.60，Intel Mac 使用提供相应归档的 v0.8.59。引擎 ZIP 或 tar.gz 内保留原始 LICENSE 与 THIRD_PARTY_NOTICES.txt。应用只使用本地转写命令，不启动 HTTP 服务。Windows 使用系统 WinMM，Mac 使用 AVFoundation。
- [Qwen3-ASR-0.6B](https://huggingface.co/Qwen/Qwen3-ASR-0.6B)、[Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0) 和 [Nano](https://huggingface.co/CohereLabs/cohere-transcribe-2.0-nano) 的上游模型声明采用 [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0)。表中 GGUF 是 cstr 提供的第三方量化版本。主程序不附带这些模型或推理二进制文件。
- Windows engine choice follows CPU capabilities. Use the filename shown by the import dialog. Mac chooses the archive for the running architecture. Models are shared across platforms. The links above point to versioned third-party releases, not artifacts built by Zephyr.

## SHA-256

```text
968e5695eaa8a6cafa2da1e080869072fdba8f3509c4b8dc1f489d519629bc91  qwen3-asr-0.6b-q4_k.gguf
3382370e11f8bc6bf69e98873af20fc8fdb04f30bdc57521640f740405f5acbe  cohere-transcribe-2-nano-q5_k.gguf
190d17c4cc5eb57cea55d4b8dae41ec1c033c6f7e8a7bd1efcd526d0cc4e9037  cohere-transcribe-2-nano-q8_0.gguf
1d20179c4e6a1025b88be8b688e0fd3889064d81e78ba035c5dc9d1e1a722960  cohere-transcribe-2-q4_k.gguf
fb8627056e18729c10128e542eb64792ccf77083c2a4f66a14999b37f1d19cbb  crispasr-windows-x86_64-cpu.zip
4b07de82322b5ab40d73e5376a59217867658bab17e11fe5c0eda07d5ca28f34  crispasr-windows-x86_64-cpu-legacy.zip
025cdb693e4ddfde8e2fb8a43bf07320572039992a4e4071a5481a42afbffd19  crispasr-macos-arm64.tar.gz
f3ff75a56541c6eb52e3d388eb2149d4f30bdc60cb8005d50beec6fe37e932fe  crispasr-macos-x86_64.tar.gz
```
