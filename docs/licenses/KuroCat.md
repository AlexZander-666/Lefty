# KuroCat 动画算法与许可

左助移植了 [KuroCat 5.2.5](https://github.com/qianyiai/KuroCat/blob/94a5bf3aed06ff6572327677be5d441b43ccc869/package.json#L1-L20) 的部分二维动画计算。上游版本固定在 [`94a5bf3a`](https://github.com/qianyiai/KuroCat/commit/94a5bf3aed06ff6572327677be5d441b43ccc869)。原项目采用 [MIT 许可](https://github.com/qianyiai/KuroCat/blob/94a5bf3aed06ff6572327677be5d441b43ccc869/LICENSE)，下附原文。

## 移植范围

左助在 [`TypingAvatar.cs`](../../src/Luobi/TypingAvatar.cs) 中移植了 KuroCat [`computeTransform` 的呼吸相位计算](https://github.com/qianyiai/KuroCat/blob/94a5bf3aed06ff6572327677be5d441b43ccc869/src/plazaSprite2dRenderer.ts#L150-L155)。每帧根据经过的时间累加相位，每秒推进 2.35 弧度，再用正弦值控制身体的轻微起伏。

[Lefty 的像素造型](../../src/Luobi/TypingAvatar.Lefty.cs)和[内置动作](../../src/Luobi/AvatarWindow.Hop.cs)由本项目绘制。黑白灰的小闪电只有两只黑眼睛和一双短脚，没有嘴巴。「小短腿开转」中两只脚分别旋转出涡流。用户也可切换到自己导入的本地头像。

动画在本机运行。左助未引入 KuroCat 的角色、皮肤、模型、音效或其他美术素材，也无需安装 Tauri 或 Three.js。

## 上游许可原文

```text
MIT License

Copyright (c) 2026 KuroCat Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
