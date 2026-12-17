import AppKit

@MainActor
func checkHomePlacement(_ check: (Bool, String) throws -> Void) throws {
    var keys = Shortcuts()
    let initial = keys
    let defaults = keys.global
    try check(keys.header == [.voice, .pin, .write] && keys.toolbar == [.scan, .simulate, .downloadLink, .faves, .settings] &&
              Set(keys.toolbar.map(\.symbol)).count == keys.toolbar.count &&
              keys.moreTools.contains(.save) && keys.moreTools.contains(.appearance) && !keys.moreTools.contains(.scan) &&
              keys.moreTools.allSatisfy { $0.parent == nil }, "home and More partition standalone commands")
    keys.place([.scan, .voice, .scan, .copyText, .workspace], in: .more, before: .recent)
    try check(keys.moreTools.prefix(2).elementsEqual([.scan, .voice]) && keys.toolbar == [.simulate, .downloadLink, .faves, .settings] &&
              keys.global == defaults && !keys.moreTools.contains(.copyText), "a group moves into More without changing key scope")
    keys.place([.voice], in: .header, before: .pin)
    keys.place([.scan], in: .toolbar, before: .simulate)
    keys.place([.tutorial, .updates], in: .header, before: .write)
    try check(keys.toolbar == initial.toolbar && keys.header.suffix(3).elementsEqual([.tutorial, .updates, .write]) &&
              !keys.moreTools.contains(.tutorial), "menu group docks in the chosen order")
    let saved = try JSONEncoder().encode(keys)
    try check(Shortcuts.decode(saved) == keys, "both bars and menu order survive profile loading")
    let oldHome = Data(#"{"bindings":{},"favorites":["voice","scan","revise","appearance","pin"],"favoritesOnly":false,"followShape":true,"anchors":{}}"#.utf8)
    let migrated = Shortcuts.decode(oldHome)
    try check(migrated.header == initial.header && migrated.toolbar == initial.toolbar,
              "unchanged previous defaults adopt the new layout")
    let oldCustom = Data(#"{"bindings":{},"favorites":["write","voice","pin"],"favoritesOnly":false,"followShape":true,"anchors":{}}"#.utf8)
    let preserved = Shortcuts.decode(oldCustom)
    try check(preserved.header == [.pin, .settings] && preserved.toolbar == [.write, .voice],
              "custom layouts retain asymmetric placement when no explicit header was saved")
    keys[.scan] = [KeyChord("9")]
    keys[.voice] = []
    keys.rename(.scan, in: .standard, to: "框选")
    keys.followShape = false
    keys.anchors["scan"] = CGPoint(x: 0.25, y: 0.75)
    keys.restoreHome()
    try check(keys.header == initial.header && keys.toolbar == initial.toolbar &&
              keys.moreTools == initial.moreTools && keys.commandRows == initial.commandRows &&
              !keys.favoritesOnly && keys.anchors.isEmpty && keys.followShape &&
              keys[.scan] == [KeyChord("9")] && keys[.voice].isEmpty &&
              keys.displayName(.scan, .standard) == "框选", "restore resets layout but keeps cleared keys and custom names")
    keys = initial
    var reduced = initial
    reduced.favoritesOnly = true
    reduced.toggleFavorite(.copyText)
    let before = LeftyCommand.allCases.filter(reduced.enabled)
    reduced.place([.scan, .voice], in: .more)
    try check(reduced.problem(.standard) == nil && reduced.moreTools == [.scan, .voice] &&
              before == LeftyCommand.allCases.filter(reduced.enabled) && !reduced.moreTools.contains(.copyText),
              "dragging in a reduced profile retains enabled tools and protected child commands")
    reduced.toggleFavorite(.downloadLink)
    reduced.toggleFavorite(.copyRecent)
    reduced.toggleFavorite(.voicePacks)
    let allowed = LeftyCommand.allCases.filter(reduced.enabled)
    let registered = reduced.global
    reduced.restoreHome()
    try check(reduced.favoritesOnly && !reduced.enabled(.downloadLink) &&
              allowed == LeftyCommand.allCases.filter(reduced.enabled) && registered == reduced.global &&
              reduced.enabled(.copyText) && reduced.enabled(.copyRecent) &&
              reduced.moreTools.contains(.voicePacks) &&
              reduced.toolbar == initial.toolbar.filter(reduced.enabled),
              "layout reset preserves removed tools, child commands and every registered chord")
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
    var avatarClicks = 0
    home.openAvatar = { avatarClicks += 1 }
    home.mark.performClick(nil)
    var launches: [LeftyCommand] = []
    home.runGlobal = { launches.append($0) }
    home.favoriteButtons[3].performClick(nil)
    home.settings.performClick(nil)
    let top = home.panel.contentView?.subviews.compactMap { $0 as? FavoriteButton }
        .filter { !$0.isHidden && $0.frame.midY == home.pinWindow.frame.midY }
        .sorted { $0.frame.minX < $1.frame.minX } ?? []
    try check(avatarClicks == 1 && launches == [.faves, .settings] &&
              top.count == 3 && top[0] === home.voice.button && top[1] === home.pinWindow &&
              top[2].toolTip?.hasPrefix(LeftyCommand.write.name(.standard)) == true &&
              home.mark.frame.maxX < top[0].frame.minX &&
              home.favoriteButtons.last === home.settings &&
              zip(home.favoriteButtons, home.favoriteButtons.dropFirst()).allSatisfy { $0.0.frame.maxX < $0.1.frame.minX },
              "the clickable avatar, header commands and two settings destinations are distinct")
    top[2].performClick(nil)
    try check(launches.last == .write && home.captureToolMenu().items.count == LeftyCommand.captureTools.count &&
              !LeftyCommand.captureTools.contains(.scan), "the header opens Quick Note and the capture submenu has separate tools")
    home.editor.string = "isolated fixture"
    home.editor.setSelectedRange(NSRange(location: 2, length: 3))
    var dispatches = 0, changes = 0
    home.runGlobal = { _ in dispatches += 1 }
    home.reordered = { _, _ in changes += 1 }
    _ = home.selectTool(.voice, flags: .command)
    _ = home.selectTool(.scan, flags: .command)
    home.reorder(.scan, at: NSPoint(x: home.more.frame.midX, y: home.more.frame.midY), final: true)
    try check(changes == 1 && dispatches == 0 && home.shortcuts.toolbar == [.simulate, .downloadLink, .faves, .settings] &&
              home.editor.string == "isolated fixture" && home.editor.selectedRange() == NSRange(location: 2, length: 3),
              "a group drop updates once, preserving the draft, selection and command safety")
    home.sortMenu([.voice, .scan], before: .recent)
    let drop = NSPoint(x: home.pinWindow.frame.midX, y: home.pinWindow.frame.midY)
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
    var look = Appearance.standard
    look.english = true
    look.dark = true
    home.applyAppearance(look)
    home.panel.level = .normal
    home.shortcuts[.scan] = [KeyChord("9")]
    home.shortcuts.rename(.scan, in: look, to: "My capture")
    var published: Shortcuts?
    home.layoutRestored = { published = $0 }
    home.restoreLayout()
    try check(published == home.shortcuts && home.shortcuts.header == initial.header &&
              home.shortcuts.toolbar == initial.toolbar && home.shortcuts.moreTools == initial.moreTools &&
              !home.shortcuts.favoritesOnly && home.shortcuts[.scan] == [KeyChord("9")] &&
              home.shortcuts.displayName(.scan, look) == "My capture" && home.style.english && !home.style.dark &&
              home.panel.level == .floating && home.panel.frame.size == Desk(style: .standard).panel.frame.size &&
              home.editor.string == "isolated fixture" && !home.panel.isVisible,
              "Back to Basics resets both bars, size, pin and appearance without touching language, draft or custom settings")
}
