import Foundation
import CoreGraphics

// Vision coordinates are bottom-up. Keep all comparisons in image pixels so a
// wide screenshot and a tall one use the same tolerances relative to text size.
enum CaptureTable {
    struct Cell {
        let text: String
        let box: CGRect
    }

    static func markdown(_ cells: [Cell]) -> [String]? {
        guard (4...1024).contains(cells.count) else { return nil }
        var characters = 0
        for cell in cells {
            let r = cell.box
            characters += cell.text.utf16.count
            guard characters <= 32_767, r.origin.x.isFinite, r.origin.y.isFinite,
                  r.size.width.isFinite, r.size.width > 0, r.size.height.isFinite, r.size.height > 0,
                  r.minX >= 0, r.minY >= 0, r.maxX <= 32_768, r.maxY <= 32_768,
                  !cell.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
                  cell.text.rangeOfCharacter(from: .newlines) == nil else { return nil }
        }

        let height = cells.map { $0.box.height }.sorted()[cells.count / 2]
        let sorted = cells.sorted { $0.box.midY > $1.box.midY }
        var rows: [[Cell]] = []
        var pitches: [CGFloat] = []
        for cell in sorted {
            guard cell.box.height >= height * 0.55, cell.box.height <= height * 1.65 else { return nil }
            if let anchor = rows.last?.first {
                let gap = anchor.box.midY - cell.box.midY
                if gap <= height * 0.38 {
                    rows[rows.count - 1].append(cell)
                    continue
                }
                // Neither a clean new baseline nor a match for the current one.
                guard gap >= height * 0.95, gap <= height * 5 else { return nil }
                pitches.append(gap)
            }
            rows.append([cell])
        }

        guard (2...128).contains(rows.count), let columns = rows.first?.count, (2...24).contains(columns),
              let smallest = pitches.min(), let largest = pitches.max(),
              largest - smallest <= max(height, smallest * 0.45) else { return nil }
        var bottom = CGFloat.greatestFiniteMagnitude
        for index in rows.indices {
            guard rows[index].count == columns else { return nil }
            rows[index].sort { $0.box.minX < $1.box.minX }
            guard let top = rows[index].map({ $0.box.maxY }).max(), top <= bottom + height * 0.08,
                  let low = rows[index].map({ $0.box.minY }).min() else { return nil }
            bottom = low
        }
        // Each column must have a common left, center or right anchor, and
        // there must be an unoccupied vertical gutter between adjacent columns.
        var previousRight: CGFloat?
        func aligned(_ values: [CGFloat]) -> Bool {
            guard let low = values.min(), let high = values.max() else { return false }
            return high - low <= height * 0.55
        }
        for column in 0..<columns {
            let boxes = rows.map { $0[column].box }
            guard aligned(boxes.map(\.minX)) || aligned(boxes.map(\.midX)) || aligned(boxes.map(\.maxX)),
                  let left = boxes.map(\.minX).min(), let right = boxes.map(\.maxX).max() else { return nil }
            if let previousRight, left - previousRight < height * 0.65 { return nil }
            previousRight = right
        }

        func line(_ contents: [String]) -> String {
            "| " + contents.joined(separator: " | ") + " |"
        }
        var output = rows.map { row in
            line(row.map { cell in
                cell.text.trimmingCharacters(in: .whitespaces)
                    .replacingOccurrences(of: "\\", with: "\\\\")
                    .replacingOccurrences(of: "|", with: "\\|")
            })
        }
        output.insert(line(Array(repeating: "---", count: columns)), at: 1)
        guard output.joined(separator: "\n").utf16.count <= 32_767 else { return nil }
        return output
    }
}
