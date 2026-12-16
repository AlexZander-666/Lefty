# 左助 · Lefty 原生离线翻译组件

将整个 Translation 目录放在对应版本的 Lefty.exe 旁，保留所有子目录。启用预览后，停笔约 450 毫秒自动翻译，Ctrl+Q 开关。首次使用时按 SHA-256 核对文件，加载单向模型，同一方向复用，切换方向或空闲约 30 秒后释放。不能混用不同版本的插件。删除组件前请退出程序。无网络请求，不写入翻译历史。长文按段和句子切分。请核对专名、数字和技术术语。

Place the entire Translation directory beside its matching Lefty.exe. The app verifies the binaries and the selected model before local CPU inference. No translation service or local translation log is used. Cancellation takes effect between inference steps. Check names, numbers and technical terms.

## 来源和许可

- 本组件使用 Helsinki-NLP 的 OPUS-MT 中英模型、Xenova 量化权重和 Lefty 共享解码器。固定修订、源链接、修改说明和许可见 [模型说明](licenses/Translation.md) 的模型来源部分。中译英模型遵守 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)，英译中模型遵守 [Apache 2.0](licenses/Apache-2.0.txt)。词表按原始 ID 顺序保存为 UTF-8。组件使用未压缩分词文件，不包含旧版托管运行时。
- [SentencePiece 0.2.1](https://github.com/google/sentencepiece/tree/v0.2.1)，Copyright Google Inc.，静态链接，见 [Apache 2.0](licenses/SentencePiece-LICENSE.txt) 以及 [Abseil](licenses/absl-LICENSE.txt)、[Darts-clone](licenses/darts_clone-LICENSE.txt)、[esaxx](licenses/esaxx-LICENSE.txt)、[protobuf-lite](licenses/protobuf-lite-LICENSE.txt)。
- [ONNX Runtime 1.32.0](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.32.0) Windows x64 CPU，见 [MIT](licenses/OnnxRuntime-LICENSE.txt) 和 [第三方声明](licenses/OnnxRuntime-THIRD-PARTY-NOTICES.txt)。
- Microsoft Visual C++ 2022 x64 Redistributable 14.44.35112. Microsoft Corporation. ONNX Runtime 的应用本地依赖，按 [Microsoft 发行条款](https://visualstudio.microsoft.com/license-terms/) 使用。
