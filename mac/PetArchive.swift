import Foundation

private enum PetFormat {
    static let skins = 50
    static let actions = 64 // Includes idle at index zero.
    static let headerSize = 20
    static let entrySize = 12
    // The palette edition shares one set of trajectories across all 50 skins.
    static let rowsStart = headerSize + actions * entrySize
    static let rowSize = 40 * 4
    static let frameSize = 4 + 36 * 4
}

private extension UnsafeRawBufferPointer {
    func petWord(at offset: Int) -> Int {
        Int(UInt32(littleEndian: loadUnaligned(fromByteOffset: offset, as: UInt32.self)))
    }
}

struct PetArchive {
    private let data: Data
    private let table: Int

    init?(data: Data) {
        guard data.count >= PetFormat.rowsStart, data.starts(with: "LEFTYP01".utf8) else { return nil }
        let table = data.withUnsafeBytes { (bytes: UnsafeRawBufferPointer) in bytes.petWord(at: bytes.count - 4) }
        let valid = data.withUnsafeBytes { (bytes: UnsafeRawBufferPointer) -> Bool in
            guard bytes.petWord(at: 8) == 1, bytes.petWord(at: 12) == PetFormat.actions else {
                return false
            }
            let rows = bytes.petWord(at: 16)
            let framesStart = PetFormat.rowsStart + rows * PetFormat.rowSize
            let paletteBytes = bytes.count - 4 - table
            let strideBytes = PetFormat.skins * 4
            guard rows > 0, framesStart < table, (table - framesStart) % PetFormat.frameSize == 0,
                  paletteBytes > 0, paletteBytes % strideBytes == 0 else {
                return false
            }
            for pixel in stride(from: PetFormat.rowsStart, to: framesStart, by: 4) {
                guard bytes.petWord(at: pixel) < paletteBytes / strideBytes else { return false }
            }
            for entry in stride(from: PetFormat.headerSize, to: PetFormat.rowsStart, by: PetFormat.entrySize) {
                let offset = bytes.petWord(at: entry)
                let count = bytes.petWord(at: entry + 4)
                guard offset >= framesStart, (offset - framesStart) % PetFormat.frameSize == 0,
                      count > 0, offset + count * PetFormat.frameSize <= table,
                      bytes.petWord(at: entry + 8) > 0 else { return false }
            }
            // Scan physical frames once, even if multiple clips refer to the same span.
            for frame in stride(from: framesStart, to: table, by: PetFormat.frameSize) {
                for row in stride(from: frame + 4, to: frame + PetFormat.frameSize, by: 4) {
                    guard bytes.petWord(at: row) < rows else { return false }
                }
            }
            return true
        }
        guard valid else { return nil }
        self.data = data
        self.table = table
    }

    func clip(skin: Int, action: Int) -> PetClip? {
        guard (0..<PetFormat.skins).contains(skin), (0..<PetFormat.actions).contains(action) else { return nil }
        let entry = PetFormat.headerSize + action * PetFormat.entrySize
        return data.withUnsafeBytes { (bytes: UnsafeRawBufferPointer) in
            let offset = bytes.petWord(at: entry)
            let count = bytes.petWord(at: entry + 4)
            // Only index short, repeating idle clips. Include the motion offsets in
            // the key so identical pixels at different locations still move.
            var sources: [Int] = []
            if action == 0, count <= 64 {
                var first: [Data: Int] = [:]
                for index in 0..<count {
                    let start = offset + index * PetFormat.frameSize
                    let key = Data(bytes[start..<(start + PetFormat.frameSize)])
                    let source = first[key] ?? index
                    if source == index { first[key] = index }
                    sources.append(source)
                }
            }
            return PetClip(data: data, palette: table + skin * 4, offset: offset, count: count,
                           durationMS: bytes.petWord(at: entry + 8), idleSources: sources)
        }
    }
}

struct PetClip {
    fileprivate let data: Data
    fileprivate let palette: Int
    fileprivate let offset: Int
    let count: Int
    let durationMS: Int
    let idleSources: [Int]

    // Read just the offsets to fit the complete path before drawing the first frame.
    var travel: (x: ClosedRange<Int>, y: ClosedRange<Int>) {
        data.withUnsafeBytes { (bytes: UnsafeRawBufferPointer) in
            var left = 0, right = 0, top = 0, bottom = 0
            for index in 0..<count {
                let start = offset + index * PetFormat.frameSize
                let x = Int(Int16(littleEndian: bytes.loadUnaligned(fromByteOffset: start, as: Int16.self)))
                let y = Int(Int16(littleEndian: bytes.loadUnaligned(fromByteOffset: start + 2, as: Int16.self)))
                left = min(left, x)
                right = max(right, x)
                top = min(top, y)
                bottom = max(bottom, y)
            }
            return (left...right, top...bottom)
        }
    }

    func frame(_ index: Int) -> PetFrame? {
        guard (0..<count).contains(index) else { return nil }
        let start = offset + index * PetFormat.frameSize
        return data.withUnsafeBytes { (bytes: UnsafeRawBufferPointer) in
            let dx = Int16(littleEndian: bytes.loadUnaligned(fromByteOffset: start, as: Int16.self))
            let dy = Int16(littleEndian: bytes.loadUnaligned(fromByteOffset: start + 2, as: Int16.self))
            var rgba = Data(count: 36 * PetFormat.rowSize)
            rgba.withUnsafeMutableBytes { (output: UnsafeMutableRawBufferPointer) in
                for y in 0..<36 {
                    let row = bytes.petWord(at: start + 4 + y * 4)
                    let source = PetFormat.rowsStart + row * PetFormat.rowSize
                    let target = y * PetFormat.rowSize
                    // Little-endian ARGB is stored as B, G, R, A. Keep straight alpha.
                    for x in stride(from: 0, to: PetFormat.rowSize, by: 4) {
                        let color = palette + bytes.petWord(at: source + x) * PetFormat.skins * 4
                        output[target + x] = bytes[color + 2]
                        output[target + x + 1] = bytes[color + 1]
                        output[target + x + 2] = bytes[color]
                        output[target + x + 3] = bytes[color + 3]
                    }
                }
            }
            return PetFrame(dx: Int(dx), dy: Int(dy), rgba: rgba)
        }
    }
}

struct PetFrame {
    let dx: Int
    let dy: Int
    let rgba: Data
}
