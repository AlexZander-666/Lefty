// Optional CPU plugin. The host authenticates and locks all assets before loading.
// Port of src/Translation/Translator.cs for the pinned Marian ONNX graphs.
#include <windows.h>
#include <onnxruntime_cxx_api.h>
#include <sentencepiece_processor.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <limits>
#include <memory>
#include <optional>
#include <string>
#include <string_view>
#include <unordered_map>
#include <utility>
#include <vector>
#include "../text.h"

namespace {
namespace fs = std::filesystem;
using namespace std::literals;
constexpr std::size_t beams = 4, hidden = 512, pad = 65000, unknown = 1, endId = 0;
constexpr int invalid = 1, badAssets = 2, cancelled = 3, failed = 4;
using Tokens = std::vector<std::string>;
using Pieces = std::vector<std::string_view>;
using Tensors = std::vector<Ort::Value>;
using Indices = std::array<std::size_t, beams>;

void check(HANDLE event) {
    if (event && WaitForSingleObject(event, 0) != WAIT_TIMEOUT) throw cancelled;
}

fs::path directory(bool chinese) {
    HMODULE self = nullptr;
    static const wchar_t anchor[] = L"LeftyTranslate";
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
        GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, anchor, &self)) throw badAssets;
    std::wstring file(32768, 0);
    const auto length = GetModuleFileNameW(self, file.data(), static_cast<DWORD>(file.size()));
    if (!length || length >= file.size()) throw badAssets;
    file.resize(length);
    return fs::path(file).parent_path() / (chinese ? L"en-zh" : L"zh-en");
}

std::string utf8(const std::wstring& text) {
    std::string bytes(text.size() * 4, 0);
    const int size = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, text.data(),
        static_cast<int>(text.size()), bytes.data(), static_cast<int>(bytes.size()), nullptr, nullptr);
    if (!size) throw invalid;
    bytes.resize(size);
    return bytes;
}

std::wstring utf16(const std::string& text) {
    std::wstring result(text.size(), 0);
    const int size = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text.data(),
        static_cast<int>(text.size()), result.data(), static_cast<int>(result.size()));
    if (!size) throw failed;
    result.resize(size);
    return result;
}

std::wstring trim(const std::wstring& text, std::wstring_view chars = L" \t\n\r\u3000") {
    const auto first = text.find_first_not_of(chars);
    if (first == text.npos) return {};
    return text.substr(first, text.find_last_not_of(chars) - first + 1);
}

bool shortEnglish(const std::wstring& text) {
    if (text.size() > 48 || std::count(text.begin(), text.end(), L' ') > 3 ||
        text.find_first_of(L".?!") < text.size() - 1) return false;
    return text.find_first_not_of(L"abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 ,.'-!?") == text.npos;
}

std::wstring punctuation(const std::wstring& source, const std::wstring& translation) {
    auto han = [](wchar_t c) { return c >= 0x3400 && c <= 0x9fff; };
    auto wide = [](wchar_t c) {
        const auto pos = L",.!?:;"sv.find(c);
        return pos == std::wstring_view::npos ? c : L"，。！？：；"[pos];
    };
    std::wstring text;
    for (auto ch : translation) {
        if (ch == L' ' && !text.empty() && L"，。！？：；、"sv.find(text.back()) != text.npos) continue;
        if (!text.empty() && text.back() == L' ' && L"，。！？：；、,.!?:;"sv.find(ch) != text.npos)
            text.pop_back();
        text += !text.empty() && han(text.back()) ? wide(ch) : ch;
    }
    if (!text.empty() && han(text.back()) && L".!?"sv.find(source.back()) != text.npos)
        text += wide(source.back());
    return text;
}

std::string readLexiconFile(const fs::path& path) {
    std::ifstream file(path, std::ios::binary | std::ios::ate);
    const std::streamoff size = file.tellg();
    if (size <= 0 || size > 64000000) throw badAssets;
    std::string data(static_cast<std::size_t>(size), '\0');
    if (!file.seekg(0).read(data.data(), size)) throw badAssets;
    return data;
}

struct Lexicon {
    // Views borrow the immutable UTF-8 file for this engine's lifetime.
    const std::string data;
    Pieces pieces;
    std::vector<uint16_t> lookup;
    sentencepiece::SentencePieceProcessor tokenizer;

    Lexicon(const Lexicon&) = delete;
    Lexicon& operator=(const Lexicon&) = delete;
    explicit Lexicon(const fs::path& dir) : data(readLexiconFile(dir / L"vocab.txt")) {
        static_assert(pad <= std::numeric_limits<uint16_t>::max());
        if (!tokenizer.LoadFromSerializedProto(readLexiconFile(dir / L"source.spm")).ok()) throw badAssets;
        lookup.reserve(pad + 1);
        pieces.reserve(pad + 1);
        std::string_view vocab(data);
        while (!vocab.empty()) {
            const auto piece = vocab.substr(0, vocab.find('\n'));
            if (piece.empty() || pieces.size() > pad) throw badAssets;
            lookup.push_back(static_cast<uint16_t>(pieces.size()));
            pieces.push_back(piece);
            vocab.remove_prefix(std::min(vocab.size(), piece.size() + 1));
        }
        if (pieces.size() != pad + 1 || pieces[0] != "</s>" ||
            pieces[unknown] != "<unk>" || pieces[pad] != "<pad>") throw badAssets;
        std::sort(lookup.begin(), lookup.end(), [this](auto a, auto b) { return pieces[a] < pieces[b]; });
        for (std::size_t i = 1; i < lookup.size(); ++i)
            if (pieces[lookup[i - 1]] == pieces[lookup[i]]) throw badAssets;
    }
    std::vector<int64_t> encode(const std::wstring& source) const {
        Tokens words;
        if (!tokenizer.Encode(utf8(source),&words).ok() || words.empty() || words.size()>=512) throw invalid;
        std::vector<int64_t> ids;
        ids.reserve(words.size()+1);
        for (const auto& word : words) {
            const auto it = std::lower_bound(lookup.begin(), lookup.end(), std::string_view(word),
                [this](auto id, auto key) { return pieces[id] < key; });
            ids.push_back(it != lookup.end() && pieces[*it] == word ? *it : static_cast<int64_t>(unknown));
        }
        ids.push_back(endId);
        return ids;
    }
};

struct Beam { std::string text; double score = 0; };
struct Choice { std::size_t id, parent; double score; };
using Paths = std::array<Beam, beams>;

std::vector<Choice> rankChoices(const float* logits, const Paths& paths, std::size_t active) {
    std::vector<Choice> choices;
    for (std::size_t b = 0; b < active; ++b) {
        const auto* row = logits + b * (pad + 1);
        std::array<std::size_t, beams * 2> best{};
        std::size_t count = 0;
        for (std::size_t id = 0; id < pad; ++id) {
            if (id == unknown) continue;
            if (count == best.size() && row[id] <= row[best.back()]) continue;
            if (count < best.size()) ++count;
            auto i = count - 1;
            while (i && row[id] > row[best[i - 1]]) {
                best[i] = best[i - 1];
                --i;
            }
            best[i] = id;
        }
        const auto maximum = row[best.front()];
        double mass = 0;
        for (std::size_t i = 0; i < pad; ++i)
            if (i != unknown) mass += std::exp(row[i] - maximum);
        if (!(mass > 0) || !std::isfinite(mass)) throw failed;
        const auto base = paths[b].score - std::log(mass);
        for (const auto id : best)
            choices.push_back({id, b, base + (row[id] - maximum)});
    }
    std::stable_sort(choices.begin(), choices.end(),
        [](const Choice& a, const Choice& b) { return a.score > b.score; });
    return choices;
}

struct Decoder {
    Ort::AllocatorWithDefaultOptions allocator;
    Tokens names;
    Tensors inputs;
    const Pieces& pieces;

    template<class T>
    Ort::Value tensor(std::initializer_list<int64_t> shape) {
        return Ort::Value::CreateTensor<T>(allocator, shape.begin(), shape.size());
    }

    explicit Decoder(const Pieces& vocab) : pieces(vocab) {}

    std::size_t index(const std::string& name) const {
        const auto it = std::find(names.begin(), names.end(), name);
        if (it == names.end()) throw badAssets;
        return static_cast<std::size_t>(it - names.begin());
    }

    void prepare(Ort::Session& decoder, const Ort::Value& encoded, int64_t length) {
        names = decoder.GetInputNames();
        const auto size = static_cast<std::size_t>(length) * hidden;
        if (encoded.GetTensorTypeAndShapeInfo().GetElementCount() != size) throw badAssets;
        inputs.reserve(names.size());
        for (const auto& name : names) {
            if (name == "input_ids") {
                inputs.push_back(tensor<int64_t>({beams, 1}));
                std::fill_n(inputs.back().GetTensorMutableData<int64_t>(), beams, static_cast<int64_t>(pad));
            } else if (name == "encoder_attention_mask") {
                inputs.push_back(tensor<int64_t>({beams, length}));
                std::fill_n(inputs.back().GetTensorMutableData<int64_t>(), beams * length, 1);
            } else if (name == "encoder_hidden_states") {
                inputs.push_back(tensor<float>({beams, length, hidden}));
                for (std::size_t i = 0; i < beams; ++i)
                    std::copy_n(encoded.GetTensorData<float>(), size, inputs.back().GetTensorMutableData<float>() + i * size);
            } else if (name == "use_cache_branch") {
                inputs.push_back(tensor<bool>({1}));
                *inputs.back().GetTensorMutableData<bool>() = false;
            } else if (name.starts_with("past_key_values.")) {
                inputs.push_back(tensor<float>({beams, 8, 0, 64}));
            } else throw badAssets;
        }
    }

    void reorder(const std::string& name, const Ort::Value& value, const Indices& parents) {
        if (!name.starts_with("present.")) throw badAssets;
        const auto position = index("past_key_values." + name.substr(8));
        const auto count = value.GetTensorTypeAndShapeInfo().GetElementCount();
        if (!count || count % (beams * hidden)) throw badAssets;
        const auto stride = count / beams;
        auto next = tensor<float>({beams, 8, static_cast<int64_t>(stride / hidden), 64});
        for (std::size_t b = 0; b < beams; ++b)
            std::copy_n(value.GetTensorData<float>() + parents[b] * stride,
                stride, next.GetTensorMutableData<float>() + b * stride);
        inputs[position] = std::move(next);
    }

    std::wstring decode(Ort::Session& decoder, Ort::RunOptions& run, int64_t length, bool quoted, HANDLE event) {
        const auto outputs = decoder.GetOutputNames();
        std::vector<const char*> keys, first, cached;
        for (const auto& name : names) keys.push_back(name.c_str());
        for (const auto& name : outputs) {
            first.push_back(name.c_str());
            if (name.find(".encoder.") == name.npos) cached.push_back(name.c_str());
        }
        auto ids = inputs[index("input_ids")].GetTensorMutableData<int64_t>();
        const auto branch = inputs[index("use_cache_branch")].GetTensorMutableData<bool>();
        Paths paths{};
        std::optional<Beam> best;
        std::size_t completed = 0;
        const auto limit = std::min<int64_t>(512, 4 * length + 32);
        for (int64_t step = 0; step < limit; ++step) {
            check(event);
            const auto& requested = step ? cached : first;
            const auto predictions = decoder.Run(run, keys.data(), inputs.data(), keys.size(),
                requested.data(), requested.size());
            if (predictions.empty() || predictions.front().GetTensorTypeAndShapeInfo().GetElementCount() != beams * (pad + 1))
                throw badAssets;
            const auto choices = rankChoices(predictions[0].GetTensorData<float>(), paths, step ? beams : 1);
            Paths next{};
            Indices parents{};
            std::size_t count = 0;
            const auto divisor = static_cast<double>(step + 1);
            for (std::size_t i = 0; i < choices.size() && count < beams; ++i) {
                const auto& c = choices[i];
                auto text = paths[c.parent].text;
                if (c.id != endId) text += pieces[c.id];
                std::wstring phrase;
                if (quoted || c.id == endId) phrase = text.empty() ? L"" : trim(utf16(text), L"▁");
                const bool closed = quoted && phrase.size() > 2 &&
                    ((phrase.front() == L'"' && phrase.back() == L'"') ||
                     (phrase.front() == L'(' && phrase.back() == L')') ||
                     (phrase.front() == L'“' && phrase.back() == L'”'));
                if (c.id == endId || closed) {
                    if (!closed && (i >= beams || phrase.empty())) continue;
                    ++completed;
                    const auto score = c.score / divisor;
                    if (!best || score > best->score)
                        best = Beam{closed ? utf8(phrase.substr(1, phrase.size() - 2)) : text, score};
                    continue;
                }
                parents[count] = c.parent;
                ids[count] = static_cast<int64_t>(c.id);
                next[count++] = {std::move(text), c.score};
            }
            if (count != beams) break;
            paths = std::move(next);
            if (completed >= beams && best && best->score >= paths[0].score / divisor) break;
            for (std::size_t i = 1; i < predictions.size(); ++i) reorder(requested[i], predictions[i], parents);
            *branch = true;
        }
        check(event);
        if (!best) throw failed;
        auto result = utf16(best->text);
        std::replace(result.begin(), result.end(), L'▁', L' ');
        return trim(result);
    }
};

// Only the vocabulary and inference graphs live between requests. The host
// holds the file locks and calls LeftyRelease before unloading this DLL.
struct Engine {
    bool chinese;
    Lexicon lexicon;
    Ort::Env env{ORT_LOGGING_LEVEL_FATAL,"Lefty"};
    Ort::Session encoder{nullptr},decoder{nullptr};
    Engine(const fs::path& dir,bool target,HANDLE event):chinese(target),lexicon(dir) {
        env.DisableTelemetryEvents();
        Ort::SessionOptions options;
        options.SetIntraOpNumThreads(2);
        options.AddConfigEntry("session.intra_op.allow_spinning","0");
        options.DisableCpuMemArena();
        check(event);
        encoder=Ort::Session(env,(dir/L"encoder_model_quantized.onnx").c_str(),options);
        check(event);
        options.AddConfigEntry("session.disable_quant_qdq","1");
        options.AddConfigEntry("session.disable_prepacking","1");
        decoder=Ort::Session(env,(dir/L"decoder_model_merged_quantized.onnx").c_str(),options);
    }
};
Engine* cached{};
std::wstring runModel(const std::wstring& source,Engine& model,HANDLE event) {
    const bool chinese=model.chinese;
    const bool quoted=chinese && shortEnglish(source);
    auto ids=model.lexicon.encode(quoted?L"\""+source+L"\"":source);
    auto& encoder=model.encoder;
    auto& decoder=model.decoder;
    check(event);
    const auto length = static_cast<int64_t>(ids.size());
    const auto cpu = Ort::MemoryInfo::CreateCpu(OrtArenaAllocator, OrtMemTypeDefault);
    const int64_t shape[]{1, length};
    std::vector<int64_t> mask(ids.size(), 1);
    Ort::Value inputs[] = {
        Ort::Value::CreateTensor<int64_t>(cpu, ids.data(), ids.size(), shape, 2),
        Ort::Value::CreateTensor<int64_t>(cpu, mask.data(), mask.size(), shape, 2)
    };
    const char* keys[]{"input_ids", "attention_mask"};
    const auto output = encoder.GetOutputNames();
    if (output.empty()) throw badAssets;
    const char* first = output.front().c_str();
    Ort::RunOptions run;
    run.SetRunLogSeverityLevel(ORT_LOGGING_LEVEL_FATAL);
    const auto encoded = encoder.Run(run, keys, inputs, 2, &first, 1);
    Decoder generation(model.lexicon.pieces);
    generation.prepare(decoder, encoded[0], length);
    auto text = generation.decode(decoder, run, length, quoted, event);
    return chinese ? punctuation(source, text) : text;
}
std::wstring document(std::wstring_view source,Engine& model,HANDLE event) {
    std::wstring out;
    // Only this call owns the source. Never retain draft text in the cached engine.
    std::unordered_map<std::wstring_view,std::wstring> translated;
    while (!source.empty()) {
        check(event);
        size_t first=source.find_first_not_of(L" \r\n\t\u2028\u2029\u3000");
        if (first==source.npos) {out+=source;break;}
        out+=source.substr(0,first);
        source.remove_prefix(first);
        const size_t end=std::min(source.find_first_of(L"\r\n\u2028\u2029"),source.size());
        size_t length=std::min<size_t>(end,190);
        if (end>length) {
            auto split=source.substr(0,length).find_last_of(L"。！？.!?；;");
            if (split==source.npos || split<60) split=source.substr(0,length).find_last_of(L" ，,、\t");
            if (split!=source.npos && split>24) length=split+1;
            if (source[length-1]>=0xd800 && source[length-1]<=0xdbff) --length;
        }
        auto segment=source.substr(0,length);
        const auto last=segment.find_last_not_of(L"\t \u3000")+1;
        const auto key=segment.substr(0,last);
        auto [it,inserted]=translated.try_emplace(key);
        if (inserted) {
            it->second=runModel(std::wstring(key),model,event);
            if (it->second.empty()) throw failed;
        }
        out+=it->second;
        out+=segment.substr(last);
        if (out.size()>32767) throw failed;
        source.remove_prefix(length);
        if (length<end && !model.chinese && last==length && !source.empty() && source.front()!=L' ') out+=L" ";
    }
    return out;
}
}

extern "C" __declspec(dllexport) void __stdcall LeftyRelease() noexcept {
    delete std::exchange(cached,nullptr);
}
extern "C" __declspec(dllexport) int __stdcall LeftyTranslate(const wchar_t* text,
    int toChinese, wchar_t* output, unsigned capacity, HANDLE cancelEvent) noexcept {
    if (!text || !output || !capacity) return invalid;
    try {
        check(cancelEvent);
        const std::wstring source(text);
        if (source.size() > 32767 || lefty::core::blank(source) || !lefty::core::validText(source))
            return invalid;
        if (!cached || cached->chinese!=(toChinese!=0)) {
            LeftyRelease();
            cached=new Engine(directory(toChinese!=0),toChinese!=0,cancelEvent);
        }
        const auto result=document(source,*cached,cancelEvent);
        check(cancelEvent);
        if (result.empty() || result.size() >= capacity) return failed;
        std::copy_n(result.c_str(), result.size() + 1, output);
        return 0;
    } catch (int code) { return code; }
    catch (...) { return failed; }
}
