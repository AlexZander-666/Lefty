using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Luobi;

internal enum FeatureEdit { Rename, Shortcut }

internal static class FeatureMenu
{
    internal static ContextMenu Create(Appearance style, Feature feature, Action<Feature, FeatureEdit> edit)
    {
        var menu = new ContextMenu { Tag = feature };
        CaptureEditor.StyleMenu(menu, style);
        void Add(FeatureEdit command, string title, Feature icon)
        {
            var item = new MenuItem { Header = title, Icon = FeatureIcons.Heading(icon, title) };
            item.Click += (_, e) =>
            {
                e.Handled = true;
                menu.IsOpen = false;
                edit(feature, command);
            };
            menu.Items.Add(item);
        }
        Add(FeatureEdit.Rename, style.English ? "Rename" : "重命名", Feature.Edit);
        Add(FeatureEdit.Shortcut, style.English ? "Set shortcut" : "设置快捷键", Feature.Shortcuts);
        return menu;
    }
}

public partial class Desk
{
    private readonly Dictionary<Feature, ContextMenu> featureMenus = new();
    internal event Action<Feature, FeatureEdit>? FeatureEditRequested;

    internal void SyncNames(KeyMap map)
    {
        shortcuts = map;
        UpdateShortcutHints();
    }

    private ContextMenu FeatureOptions(Feature feature)
    {
        if (!featureMenus.TryGetValue(feature, out var menu))
        {
            menu = FeatureMenu.Create(appearance, feature, RequestFeatureEdit);
            featureMenus.Add(feature, menu);
        }
        return menu;
    }

    private void RequestFeatureEdit(Feature f, FeatureEdit edit)
    {
        if (quitting || IsModal || waiting) return;
        CancelHomeReorder();
        FeatureEditRequested?.Invoke(f, edit);
    }

    // More already uses its ContextMenu property for the draggable left-click menu.
    private void OpenFeatureOptions(Feature feature)
    {
        if (quitting || IsModal || waiting) return;
        var menu = FeatureMenu.Create(appearance, feature, RequestFeatureEdit);
        menu.PlacementTarget = More;
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
    }
}
