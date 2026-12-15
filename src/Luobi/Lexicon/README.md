# 离线拼音词库

参考 [web-pinyin-ime 的词库处理说明](https://github.com/dongyuwei/web-pinyin-ime#the-pinyin-dict-source)，直接取用 [Android PinyinIME 的原始词频表](https://android.googlesource.com/platform/packages/inputmethods/PinyinIME/+/49aebad1c1cfbbcaa9288ffed5161e79e57c3679/jni/data/rawdict_utf16_65105_freq.txt)。上游版本固定在 2014 年的提交，适合常用字词，流行词及专有名词可能缺失。原始版权声明和 Apache 2.0 许可见 [PinyinIME-NOTICE.txt](../../../docs/licenses/PinyinIME-NOTICE.txt)。

纸波纹修改了数据的筛选、排序、权重、编码与压缩方式。保留第三列为 0 的 55,320 项，以拼音和首字母匹配，保留音节边界，使用负对数词频作为分词成本。单独嵌入压缩词表，首次查询时才加载。原生 WPF 界面和本地候选检索不依赖浏览器、Android 服务、第三方运行时或外部请求。应用名作为本地词条单独添加，不回写词表。

在此目录使用 Python 3.11 可重建 `pinyin.gz`。常规构建和输入无需 Python 或网络。

```python
import base64, gzip, hashlib, math, pathlib, urllib.request
url = "https://android.googlesource.com/platform/packages/inputmethods/PinyinIME/+/49aebad1c1cfbbcaa9288ffed5161e79e57c3679/jni/data/rawdict_utf16_65105_freq.txt?format=TEXT"
raw = base64.b64decode(urllib.request.urlopen(url, timeout=60).read())
assert hashlib.sha256(raw).hexdigest() == "408700f28a56091fa07f3b849a0f134fbfc71e6b2ae9b3f52973a5b076f599ff"
rows = [line.split() for line in raw.decode("utf-16").splitlines()]
items = [(float(f), word, "'".join(py)) for word, f, flag, *py in rows if flag == "0"]
total = sum(f for f, _, _ in items)
items.sort(key=lambda row: -row[0])
with gzip.GzipFile("pinyin.gz", "wb", mtime=0) as output:
    output.write(b"# Modified by Luobi from Android PinyinIME (Apache-2.0)\n")
    for f, word, py in items:
        output.write(f"{word} {py} {round(100 * math.log(total / f))}\n".encode())
```
