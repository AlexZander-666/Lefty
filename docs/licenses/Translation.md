# Windows 本机翻译 · Offline translation

Lefty 使用赫尔辛基大学语言技术研究组（Helsinki-NLP）的 OPUS-MT 在本机进行中英互译。分词和推理使用本地 CPU，原文和译文无需发送到翻译服务。固定版本的原始文件共 231,074,694 字节，共享权重与输出层后为 164,512,204 字节，按 ID 存储词表后为 162,530,166 字节。原生版保留未压缩的分词模型和词表。机器翻译可能误译专名、数字和技术术语，请核对原文。

## 模型来源与许可

| 方向 | 原始模型与分词文件 | ONNX 量化权重 | 原模型许可 |
| --- | --- | --- | --- |
| 中译英 | [Helsinki-NLP/opus-mt-zh-en](https://huggingface.co/Helsinki-NLP/opus-mt-zh-en/blob/cf109095479db38d6df799875e34039d4938aaa6/README.md) | [Xenova/opus-mt-zh-en](https://huggingface.co/Xenova/opus-mt-zh-en/blob/39d480d52a9ea3065a1f117adfe4dbc55de10e6f/README.md) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) |
| 英译中 | [Helsinki-NLP/opus-mt-en-zh](https://huggingface.co/Helsinki-NLP/opus-mt-en-zh/blob/408d9bc410a388e1d9aef112a2daba955b945255/README.md) | [Xenova/opus-mt-en-zh](https://huggingface.co/Xenova/opus-mt-en-zh/blob/046f55aec303cdee3e0318604406d4df20f1e8ea/README.md) | [Apache License 2.0](Apache-2.0.txt) |

OPUS-MT by the Language Technology Research Group at the University of Helsinki. Xenova provides the ONNX conversions and quantized weights. Both conversion cards identify the original models and list no separate license. Lefty modifies each decoder to reference identical embedding bytes in the corresponding encoder using [ONNX external data](https://github.com/onnx/onnx/blob/v1.17.0/docs/ExternalData.md). Both decoder branches now share one output projection after the conditional. The weights are unchanged. No endorsement is implied.

## 构建时准备模型

在仓库根目录执行 `./scripts/prepare-translation.ps1`。脚本分别检查 `artifacts/translation-check/zh-en` 和 `artifacts/translation-check/en-zh` 内的五个文件。

- Helsinki-NLP 提供 `config.json`、`source.spm` 和 `vocab.json`。
- 支持 System.Text.Json 的 PowerShell 打包时将词表按原始 ID 排列为 UTF-8 的 `vocab.txt`（从第 0 行起，LF 分隔），校验两个方向各 65,001 个词条对应的固定摘要。模型、分词器及词条内容保持原样。
- Xenova 的 `onnx/` 目录提供 `encoder_model_quantized.onnx` 和 `decoder_model_merged_quantized.onnx`。

准备脚本须先于原生插件构建运行。脚本保留上游文件，另在 `shared/<方向>/` 生成两个解码器并校验 SHA-256。发行目录只放共享版解码器和同方向的原始编码器、分词与词表文件，两份 ONNX 文件必须放在一起。运行时无需还原文件。

脚本内的字节位置和结果哈希只适用于上述固定版本。更换版本时，用安装了 `onnx==1.17.0` 的 Python 环境在根目录运行 `python scripts/verify-translation.py`。该可选维护检查在内存中从原始图重建参考版本，核对权重唯一位置、分支运算和序列化结果，回读外部数据后执行 ONNX 检查。普通构建与使用无需 Python。

当前解码器引用编码器内偏移 302190 处的 33,280,512 字节嵌入。首次解码与带缓存解码均输出 512 维隐藏状态，父图统一执行原有的 Transpose、DequantizeLinear、MatMul 和 Add。输出词表、注意力缓存、四路束搜索和模型精度保持不变。沿用 [ONNX Runtime 的会话选项](https://github.com/microsoft/onnxruntime/blob/main/include/onnxruntime/core/session/onnxruntime_session_options_config_keys.h)，仅在解码器允许常量反量化并禁用额外预打包，避免反复展开词表矩阵。升级模型或运行库后应复测双向译文、取消、峰值内存与首次加载。

脚本逐个核对 SHA-256，已通过校验的文件可离线复用。缺失或校验失败时，脚本从 Hugging Face 对应的固定修订下载到临时文件，校验通过后才放入目标目录。若下载失败，恢复网络后重跑同一命令即可。脚本仅处理模型文件，无需提供草稿、截图或账户凭据。

## 构建原生插件

使用 PowerShell 7、MSVC x64、Windows SDK、CMake 和 Ninja。准备 [ONNX Runtime 1.32.0](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.32.0) 解包目录，默认读取用户目录下的 `.nuget/packages/microsoft.ml.onnxruntime/1.32.0`，也可传入 `-Ort`。脚本使用 Visual C++ 14.44.35112 运行库，首次构建从 GitHub 获取 SentencePiece 0.2.1 并校验摘要。

```powershell
.\scripts\prepare-translation.ps1
.\native\core\translation\build.ps1 -Cache artifacts/translation-check
.\native\build.ps1 -Rebuild -Test
.\native\core\tests\run.ps1 -Translation
.\native\package.ps1 -Existing -Translation
```

插件生成在 `artifacts/core/Translation`，构建时同步更新 `native/core/translation/manifest.h`。宿主按此清单验证组件。见[组件说明](../../native/core/translation/README.md)、[ONNX Runtime 许可](OnnxRuntime-LICENSE.txt)和[第三方声明](OnnxRuntime-THIRD-PARTY-NOTICES.txt)。
