import Foundation

// The app bundle contains the same UTF-8 frequency table as Windows, already
// decompressed at packaging time. See src/Luobi/Lexicon/README.md.
enum Pinyin {
    struct Candidate {
        let text: String
        let used: Int
    }

    private struct Word {
        let text: String
        let spelling: [UInt8]
        let initials: [UInt8]
        let cost: Int

        init(_ text: String, _ spelling: String, _ cost: Int) {
            self.text = text
            self.spelling = Array(spelling.utf8)
            self.initials = spelling.split(separator: "'").compactMap { $0.utf8.first }
            self.cost = cost
        }

        // Positive lengths consume that part of the input. An incomplete
        // spelling returns -1 and an incompatible one returns 0.
        func match(_ keys: [UInt8], from start: Int) -> Int {
            var i = start
            for letter in spelling {
                if i == keys.count { return -1 }
                if letter == 39 && keys[i] != letter { continue }
                if letter != keys[i] { return 0 }
                i += 1
            }
            return i - start + (i < keys.count && keys[i] == 39 ? 1 : 0)
        }
    }

    private static let words: [UInt8: [Word]] = {
        guard let url = Bundle.main.url(forResource: "pinyin", withExtension: nil),
              let data = try? String(contentsOf: url, encoding: .utf8) else { return [:] }
        var buckets: [UInt8: [Word]] = [122: [Word("纸波纹", "zhi'bo'wen", 1000)]]
        for line in data.split(separator: "\n") where !line.hasPrefix("#") {
            let fields = line.split(separator: " ")
            guard fields.count == 3, let key = fields[1].utf8.first,
                  let cost = Int(fields[2]), (0...10000).contains(cost) else { continue }
            buckets[key, default: []].append(Word(String(fields[0]), String(fields[1]), cost))
        }
        return buckets
    }()

    static var available: Bool { !words.isEmpty }

    static func find(_ input: String) -> [Candidate] {
        let keys = Array(input.lowercased().replacingOccurrences(of: "ü", with: "v").utf8)
        let n = keys.count
        guard (1...48).contains(n), keys[0] != 39,
              keys.allSatisfy({ (97...122).contains($0) || $0 == 39 }) else { return [] }
        var direct = [Candidate](), abbreviated = [Candidate]()
        var completions = [Candidate](), parts = [Candidate]()
        var costs = [Int](repeating: Int.max, count: n + 1)
        var phrases = [String](repeating: "", count: n + 1)
        costs[n] = 0

        // Prefer exact words, then the lowest-cost whole sentence, but keep
        // shorter matches so choosing just a prefix preserves the remaining keys.
        for start in (0..<n).reversed() {
            guard let bucket = words[keys[start]] else { continue }
            for word in bucket {
                let used = word.match(keys, from: start)
                if start == 0 {
                    let full = Candidate(text: word.text, used: n)
                    if used == n && n > 1 { direct.append(full) }
                    else if word.initials == keys { abbreviated.append(full) }
                    else if used < 0 && completions.count < 6 { completions.append(full) }
                    else if used > 0 { parts.append(Candidate(text: word.text, used: used)) }
                }
                guard used > 0, costs[start + used] != Int.max else { continue }
                let total = costs[start + used] + word.cost
                if total < costs[start] {
                    costs[start] = total
                    phrases[start] = word.text + phrases[start + used]
                }
            }
        }
        if n > 1 && direct.isEmpty && !phrases[0].isEmpty {
            direct.append(Candidate(text: phrases[0], used: n))
        }
        var seen = Set<String>()
        let ranked = direct + abbreviated + completions + parts.sorted { $0.used > $1.used }
        return ranked.filter { seen.insert($0.text).inserted }
    }
}
