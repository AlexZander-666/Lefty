#pragma once

#include <algorithm>
#include <cwctype>
#include <string>
#include <string_view>
#include <vector>

namespace lefty::media::detail {
// Same regular-grid heuristics as src/Screen/TableLayout.cs. Never infer
// missing cells or stretch an irregular paragraph into a table.
inline std::wstring markdown(std::wstring_view boxes) {
    struct Word {
        int left, center, right, height;
        std::wstring_view text;
    };
    std::vector<Word> words;
    std::vector<int> heights;
    while (!boxes.empty()) {
        int fields[4]{};
        for (int& value : fields) {
            if (boxes.empty() || boxes.front() < L'0' || boxes.front() > L'9') return {};
            while (!boxes.empty() && boxes.front() >= L'0' && boxes.front() <= L'9') {
                value = value * 10 + boxes.front() - L'0';
                if (value > 65535) return {};
                boxes.remove_prefix(1);
            }
            if (boxes.empty() || boxes.front() != L'\t') return {};
            boxes.remove_prefix(1);
        }
        auto [x, y, width, height] = fields;
        auto end = boxes.find(L'\n');
        auto text = boxes.substr(0, end);
        boxes.remove_prefix(end == boxes.npos ? boxes.size() : end + 1);
        while (!text.empty() && iswspace(text.front())) text.remove_prefix(1);
        while (!text.empty() && iswspace(text.back())) text.remove_suffix(1);
        if (text.empty() || !width || !height) return {};
        words.push_back({x, y + height / 2, x + width, height, text});
        heights.push_back(height);
    }
    if (words.size() < 4) return {};
    std::sort(heights.begin(), heights.end());
    const int unit = heights[heights.size() / 2];
    std::sort(words.begin(), words.end(), [](auto a, auto b) { return a.center < b.center; });
    std::vector<int> starts;
    std::wstring result;
    size_t rows{};
    for (auto first = words.begin(); first != words.end();) {
        auto last = first;
        while (last != words.end() && last->center - first->center <= unit * 0.65) ++last;
        std::sort(first, last, [](auto a, auto b) { return a.left < b.left; });
        size_t column{};
        int right{};
        if (rows) result += L"\r\n";
        for (auto it = first; it != last; ++it) {
            if (!column || it->left - right > unit * 1.35) {
                if (!rows) starts.push_back(it->left);
                if (column >= starts.size() || std::abs(it->left - starts[column]) > unit) return {};
                result += column++ ? L" | " : L"| ";
            } else if (it->left - right > unit * 0.18) result += L' ';
            for (wchar_t ch : it->text) {
                if (ch == L'<') result += L"&lt;";
                else if (ch == L'>') result += L"&gt;";
                else {
                    if (ch == L'|' || ch == L'\\') result += L'\\';
                    result += ch;
                }
            }
            right = it->right;
        }
        if (column < 2 || column != starts.size()) return {};
        result += L" |";
        if (!rows++) {
            result += L"\r\n|";
            for (size_t i = 0; i < column; ++i) result += L" --- |";
        }
        first = last;
    }
    return rows < 2 ? std::wstring{} : result;
}
}
