import AppKit

// Exercise the same text delegate as the editor, without activating a window or the microphone.
@MainActor
func quickPerformanceChecks(_ check: (Bool, String) throws -> Void) throws {
    let note = Quick(style: .standard)
    note.prepare(.write)
    note.panel.makeFirstResponder(note.editor)
    note.replace(NSRange(location: 0, length: 0), with: "a")
    let original = note.panel.frame
    let passes = note.layoutPass
    let revision = note.revision
    for _ in 0..<12 {
        note.replace(NSRange(location: note.editor.string.utf16.count, length: 0), with: "a")
    }
    try check(note.revision > revision && note.layoutPass == passes && note.panel.frame == original &&
              note.editor.string == String(repeating: "a", count: 13),
              "same-line input edits the text without repositioning Quick Note controls")
    note.replace(NSRange(location: 13, length: 0), with: "\nb\nc")
    try check(note.panel.frame.height > original.height && note.panel.frame.maxY == original.maxY &&
              note.layoutPass == passes + 1, "a multiline insertion grows once below the original top edge")

    note.prepare(.recent)
    let historyFrame = note.panel.frame
    let before = note.revision
    note.editor.string = String(repeating: "隐藏回填\n", count: 50)
    note.editor.didChangeText()
    try check(!note.panel.isVisible && note.mode == .recent && note.panel.frame == historyFrame &&
              note.revision > before, "an inactive draft can change without replacing the recent notes view")
    note.prepare(.write)
    try check(note.panel.frame.height == 160 && !note.panel.isVisible && note.editor.string.hasPrefix("隐藏回填"),
              "reopening the editor measures the hidden draft and caps its viewport")
    note.replace(NSRange(location: 0, length: note.editor.string.utf16.count), with: "a")
    try check(note.panel.frame.size == original.size, "shortening a long draft restores compact Quick Note")
}
