import AppKit

@MainActor
func checkHomePlacement(_ check: (Bool, String) throws -> Void) throws {
    var keys = Shortcuts()
    let initial = keys
    let defaults = keys.global
    try check(keys.header == [.appearance, .pin, .settings] && keys.toolbar == [.voice, .scan, .revise] &&
              keys.moreTools.contains(.save) && !keys.moreTools.contains(.scan) &&
              keys.moreTools.allSatisfy { $0.parent == nil }, "home and More partition standalone commands")
    keys.place([.scan, .voice, .scan, .copyText, .workspace], in: .more, before: .write)
    try check(keys.moreTools.prefix(2).elementsEqual([.scan, .voice]) && keys.toolbar == [.revise] &&
              keys.global == defaults && !keys.moreTools.contains(.copyText), "a group moves into More without changing key scope")
    keys.place([.voice, .scan], in: .toolbar, before: .revise)
    keys.place([.tutorial, .updates], in: .header, before: .settings)
    try check(keys.toolbar == initial.toolbar && keys.header.suffix(3).elementsEqual([.tutorial, .updates, .settings]) &&
              !keys.moreTools.contains(.tutorial), "menu group docks in the chosen order")
    let saved = try JSONEncoder().encode(keys)
    try check(Shortcuts.decode(saved) == keys, "both bars and menu order survive profile loading")
    var reduced = initial
    reduced.favoritesOnly = true
    reduced.toggleFavorite(.copyText)
    let before = LeftyCommand.allCases.filter(reduced.enabled)
    reduced.place([.scan, .voice], in: .more)
    try check(reduced.problem(.standard) == nil && reduced.moreTools == [.scan, .voice] &&
              before == LeftyCommand.allCases.filter(reduced.enabled) && !reduced.moreTools.contains(.copyText),
              "dragging in a reduced profile retains enabled tools and protected child commands")
    let rowOrder = keys.commandRows
    keys.sortRows([.voice, .scan], before: .write, filter: "")
    try check(keys.commandRows.prefix(2).elementsEqual(rowOrder.filter { $0 == .scan || $0 == .voice }) &&
              Set(keys.commandRows) == Set(rowOrder), "settings reorder preserves all command identities")
    var selection = ToolSelection()
    let order: [LeftyCommand] = [.voice, .scan, .revise, .tutorial]
    selection.select(.tutorial, in: order, flags: .command)
    selection.select(.voice, in: order, flags: .control)
    try check(selection.group(.voice, in: order) == [.voice, .tutorial], "Command and Control support disjoint selection")
    selection.select(.scan, in: order, flags: .shift)
    try check(selection.items == [.voice, .scan], "Shift anchors the selection in visual order")
    selection.select(.tutorial, in: order, flags: [.command, .shift])
    try check(selection.items.count == 4 && selection.select(.scan, in: order, flags: []) &&
              selection.items.isEmpty, "add a range then dismiss it without invoking a tool")
    var confirmation = initial
    try check(confirmation.typingConfirmation == KeyChord("5") && confirmation[.guide] == [KeyChord("5")],
              "typing confirmation shares the local help key only while awaiting a target")
    confirmation.typingConfirmation = KeyChord("4")
    try check(confirmation.problem(.standard) != nil, "temporary confirmation cannot replace a global binding")
    confirmation.typingConfirmation = nil
    let cleared = try JSONEncoder().encode(confirmation)
    try check(Shortcuts.decode(cleared).typingConfirmation == nil, "clearing confirmation persists across restarts")
    let home = Desk(style: .standard)
    home.editor.string = "isolated fixture"
    home.editor.setSelectedRange(NSRange(location: 2, length: 3))
    var dispatches = 0, changes = 0
    home.runGlobal = { _ in dispatches += 1 }
    home.reordered = { _, _ in changes += 1 }
    _ = home.selectTool(.voice, flags: .command)
    _ = home.selectTool(.scan, flags: .command)
    home.reorder(.scan, at: NSPoint(x: home.more.frame.midX, y: home.more.frame.midY), final: true)
    try check(changes == 1 && dispatches == 0 && home.shortcuts.toolbar == [.revise] &&
              home.editor.string == "isolated fixture" && home.editor.selectedRange() == NSRange(location: 2, length: 3),
              "a group drop updates once, preserving the draft, selection and command safety")
    home.sortMenu([.voice, .scan], before: .write)
    let drop = NSPoint(x: home.languageTheme.frame.midX, y: home.languageTheme.frame.midY)
    home.dragFromMenu([.scan, .voice], screen: home.panel.convertPoint(toScreen: drop), final: true)
    try check(changes >= 2 && dispatches == 0 && home.shortcuts.header.prefix(2).elementsEqual([.voice, .scan]) &&
              !home.shortcuts.moreTools.contains(.voice), "move the sorted popover group to Home in one operation")
    var crowded = initial
    crowded.place(crowded.moreTools, in: .header)
    home.shortcuts = crowded
    home.setWorkspaceSize(CGSize(width: 352, height: 210))
    let mounted = home.panel.contentView?.subviews.compactMap { $0 as? FavoriteButton }.filter { !$0.isHidden } ?? []
    try check(!home.settings.isHidden && !home.menuRows.isEmpty &&
              mounted.allSatisfy { !$0.frame.intersects(home.more.frame) && !$0.frame.intersects(home.tip.frame) },
              "narrow headers preserve settings and expose displaced icons in More")
}
