using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal partial class ShortcutEditor : Window
{
    private readonly Func<KeyMap, string?> apply;
    private readonly Appearance style;
    private readonly KeyMap initial;
    private Chord? warnedConflict;
    private bool favorites;
    private Button? recording;
    private string previous = "";
    private Feature action;
    private int slot;
    internal KeyMap Value { get; private set; }

    internal ShortcutEditor(Appearance style, KeyMap initial, Func<KeyMap, string?> apply, bool favorites = false,
        Action<Window>? downloads = null)
    {
        this.apply = apply;
        this.style = style;
        this.initial = Value = initial;
        InitializeComponent();
        Palette.Apply(this, style);
        KeysPage.Content = L("快捷键", "Keyboard shortcuts");
        PinsPage.Content = L("常用功能", "Favorites");
        Reset.Content = L("恢复默认", "Reset to defaults");
        ClearPins.Content = L("清空选择", "Clear selection");
        Downloads.Content = L("功能下载", "Downloads");
        Downloads.IsEnabled = downloads != null;
        Downloads.Click += (_, _) => downloads?.Invoke(this);
        ClearFilter.ToolTip = L("清除搜索", "Clear search");
        AutomationProperties.SetName(ClearFilter, (string)ClearFilter.ToolTip);
        Prompt.Text = L("搜索功能或组合键", "Search actions or shortcuts");
        AutomationProperties.SetName(Filter, Prompt.Text);
        NoResults.Text = L("没有找到匹配的功能。", "No matching actions.");
        SelectPage(favorites);
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxHeight = area.Height;
            MaxWidth = area.Width;
        };
        Deactivated += (_, _) => StopRecording();
    }

    private string L(string zh, string en) => style.English ? en : zh;
    private string Label(Feature feature) => Features.Name(feature, style.English);

    internal void RestoreFeature(Feature feature)
    {
        Value = Value.ChangePin(feature, true);
        Filter.Clear();
        BuildRows();
    }

    private void SelectPage(bool showPins)
    {
        StopRecording();
        favorites = showPins;
        foreach (var page in new[] { KeysPage, PinsPage })
        {
            bool active = (page == PinsPage) == favorites;
            page.SetResourceReference(BackgroundProperty, active ? "Accent" : "Paper");
            page.SetResourceReference(ForegroundProperty, active ? "OnAccent" : "Secondary");
            if (active) Title = (string)page.Content;
        }
        Downloads.Visibility = PinActions.Visibility = favorites ? Visibility.Visible : Visibility.Collapsed;
        RemoveUnused.Content = Value.Removed ? L("恢复全部功能", "Restore all features") : L("移除不常用", "Remove unused");
        KeysPage.ToolTip = L("选择组合键修改，＋ 添加，× 移除。", "Select an action to edit. Use + to add or × to remove.");
        PinsPage.ToolTip = L("底栏默认优先显示常用功能。在首页长按图标可在同一栏内拖动排序。关联项会同步勾选。独立组件可从「功能下载」重装，语音包单独管理。",
            "Favorites come first by default. Hold and drag a home icon within its toolbar to reorder it. Linked items change together. Reinstall components in Downloads. Voice packs are managed separately.");
        AutomationProperties.SetHelpText(KeysPage, (string)KeysPage.ToolTip);
        AutomationProperties.SetHelpText(PinsPage, (string)PinsPage.ToolTip);
        FileNotice.Visibility = PinActions.Visibility;
        FileNotice.Text = Value.Removed
            ? L("应用时将卸载取消勾选的独立组件。", "Applying uninstalls unchecked components.")
            : L("「移除不常用」会停用未选功能及快捷键，并卸载对应独立组件。",
                "Remove unused disables unselected tools and shortcuts and uninstalls their components.");
        Filter.Clear();
        BuildRows();
        ListScroll.ScrollToTop();
    }

    private void BuildRows()
    {
        Rows.Children.Clear();
        var pins = Value.Pins;
        PinCount.Text = L($"已选 {pins.Length} 项", $"{pins.Length} selected");
        ClearPins.IsEnabled = pins.Length != 0;
        var conflict = Value.Conflict();
        if (favorites)
        {
            foreach (var feature in pins.Concat(Features.All.Where(Features.CanPin).Except(pins)))
                AddFavorite(feature, pins);
        }
        else
        {
            foreach (var feature in Features.All) AddShortcut(feature, conflict);
        }
        UpdateFilter();
        UpdateStatus();
        // Rebuilding the same rows or switching pages must not repeat a warning.
        if (IsVisible && conflict != null && conflict != warnedConflict)
            Confirmation.Notify(this, style, Message.Text);
        warnedConflict = conflict;
    }

    private static Button ActionButton(string tag, string content, string help, Action? click = null)
    {
        var button = new Button
        {
            Content = content, Tag = tag, ToolTip = help, Padding = new Thickness(6, 3, 6, 3),
            MinWidth = 28, MinHeight = 28, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, help);
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    private void AddFavorite(Feature feature, Feature[] pins)
    {
        string label = Label(feature);
        int index = Array.IndexOf(pins, feature);
        var row = new DockPanel { Tag = feature, Margin = new Thickness(8, 3, 6, 3) };
        string scope = Features.Scope(feature, style.English);
        if (initial.Removed)
        {
            if (!initial.Enabled(feature))
                scope += index < 0 ? L(" · 已移除，勾选恢复", " · Removed, check to restore") : L(" · 待恢复", " · Will restore");
            else if (index < 0)
                scope += L(" · 待移除", " · Will remove");
        }
        string keys = Value.Hint(feature);
        var check = new CheckBox
        {
            Tag = "pin", IsChecked = index >= 0, Cursor = Cursors.Hand,
            Content = Description(feature, keys.Length == 0 ? label : label + "  " + Value.KeysFor(feature)[0], scope),
            ToolTip = keys.Length == 0 ? null : keys,
            VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 32,
            Padding = new Thickness(8, 4, 4, 4), FontSize = 14
        };
        check.SetResourceReference(ForegroundProperty, "Ink");
        AutomationProperties.SetName(check, label);
        AutomationProperties.SetAcceleratorKey(check, keys);
        AutomationProperties.SetHelpText(check, scope);
        check.Click += (_, _) =>
        {
            bool keyboard = !check.IsMouseOver;
            Value = Value.ChangePin(feature, check.IsChecked == true);
            BuildRows();
            if (IsVisible && keyboard)
            {
                var updated = Rows.Children.Cast<DockPanel>().Single(r => Equals(r.Tag, feature));
                updated.Children.OfType<CheckBox>().Single().Focus();
            }
        };
        if (index >= 0)
        {
            void Move(int direction)
            {
                var ordered = pins.ToArray();
                int next = index + direction;
                (ordered[next], ordered[index]) = (ordered[index], ordered[next]);
                Value = Value.WithPins(ordered) with
                {
                    HomeOrder = Value.HomeOrder == null ? null : ordered.Union(Value.HomeOrder).ToArray()
                };
                BuildRows();
                if (!IsVisible) return;
                var moved = (DockPanel)Rows.Children[next];
                var arrow = moved.Children.OfType<Button>().Single(b => Equals(b.Tag, direction == 1 ? "down" : "up"));
                if (arrow.IsEnabled) arrow.Focus();
                else moved.Children.OfType<CheckBox>().Single().Focus();
                moved.BringIntoView();
            }
            var down = ActionButton("down", "↓", L("下移 ", "Move down ") + label, () => Move(1));
            var up = ActionButton("up", "↑", L("上移 ", "Move up ") + label, () => Move(-1));
            down.IsEnabled = index < pins.Length - 1;
            up.IsEnabled = index > 0;
            DockPanel.SetDock(down, Dock.Right);
            DockPanel.SetDock(up, Dock.Right);
            row.Children.Add(down);
            row.Children.Add(up);
        }
        row.Children.Add(check);
        Rows.Children.Add(row);
    }

    private void AddShortcut(Feature feature, Chord? conflict)
    {
        var row = new DockPanel { Tag = feature, Margin = new Thickness(8, 5, 6, 5) };
        string name = Label(feature);
        var keys = Value.KeysFor(feature);
        var choices = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(choices, Dock.Right);
        row.Children.Add(choices);
        Button Bind(int index, string tag, string text, string help)
        {
            var button = ActionButton(tag, text, help);
            button.Click += (_, _) => BeginRecording(button, feature, index);
            button.LostKeyboardFocus += (_, _) => { if (recording == button) StopRecording(); };
            return button;
        }
        if (keys.Length > 0)
        {
            var add = Bind(keys.Length, "add", "+", L("添加快捷键 · ", "Add shortcut · ") + name);
            add.FontSize = 16;
            DockPanel.SetDock(add, Dock.Right);
            row.Children.Insert(0, add);
        }
        for (int i = 0; i < Math.Max(keys.Length, 1); ++i)
        {
            int index = i;
            string text = keys.Length == 0 ? L("设置快捷键", "Assign") : keys[i].ToString();
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var key = Bind(i, "bind" + i, text, name + " · " + text);
            key.MinWidth = 92;
            key.Margin = new Thickness(0, 2, 0, 2);
            key.SetResourceReference(BackgroundProperty, "Layer");
            if (keys.Length != 0 && keys[i] == conflict)
            {
                key.Content = "!  " + text;
                key.FontWeight = FontWeights.Bold;
            }
            line.Children.Add(key);
            if (keys.Length > 0)
            {
                var remove = ActionButton("remove" + i, "×", L("移除 ", "Remove ") + name + " · " + text,
                    () => SetKey(feature, index, null));
                remove.FontSize = 16;
                remove.SetResourceReference(ForegroundProperty, "Secondary");
                line.Children.Add(remove);
            }
            choices.Children.Add(line);
        }
        row.Children.Add(Description(feature, name, Value.Enabled(feature) ? Features.Scope(feature, style.English) :
            L("已移除 · 到常用功能恢复", "Removed · Restore in Favorites")));
        Rows.Children.Add(row);
    }

    private static DockPanel Description(Feature feature, string name, string details)
    {
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var symbol = new System.Windows.Shapes.Path
        {
            Data = FeatureIcons.For(feature), StrokeThickness = 1.7, Width = 24, Height = 24,
            StrokeStartLineCap = System.Windows.Media.PenLineCap.Round, StrokeEndLineCap = System.Windows.Media.PenLineCap.Round,
            StrokeLineJoin = System.Windows.Media.PenLineJoin.Round, Margin = new Thickness(0, 1, 9, 1),
            LayoutTransform = new System.Windows.Media.ScaleTransform(.8, .8)
        };
        symbol.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Ink");
        row.Children.Add(symbol);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        info.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, FontSize = 14 });
        var scope = new TextBlock { Text = details, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        scope.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        info.Children.Add(scope);
        row.Children.Add(info);
        return row;
    }

    private void UpdateFilter()
    {
        string query = Filter.Text.Trim();
        Prompt.Visibility = Filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearFilter.Visibility = Filter.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        int count = 0;
        foreach (FrameworkElement row in Rows.Children)
        {
            var feature = (Feature)row.Tag;
            bool visible = query.Length == 0 || Label(feature).Contains(query, StringComparison.OrdinalIgnoreCase)
                || Features.Scope(feature, style.English).Contains(query, StringComparison.OrdinalIgnoreCase)
                || Value.KeysFor(feature).Any(key => key.ToString().Contains(query, StringComparison.OrdinalIgnoreCase));
            row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible) count++;
        }
        NoResults.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BeginRecording(Button button, Feature feature, int index)
    {
        bool cancel = recording == button;
        StopRecording();
        if (cancel) return;
        (recording, action, slot, previous) = (button, feature, index, (string)button.Content);
        button.Content = button.Tag is "add" ? "…" : L("按下组合键…", "Press keys…");
        AutomationProperties.SetName(button, Label(feature) + " · " + L("按下组合键…", "Press keys…"));
        button.SetResourceReference(BackgroundProperty, "Accent");
        button.SetResourceReference(ForegroundProperty, "OnAccent");
        UpdateStatus();
        button.UpdateLayout();
        button.BringIntoView();
    }

    private void StopRecording()
    {
        if (recording == null) return;
        var button = recording;
        recording = null;
        button.Content = previous;
        AutomationProperties.SetName(button, (string)button.ToolTip);
        if (button.Tag is "add") button.ClearValue(BackgroundProperty);
        else button.SetResourceReference(BackgroundProperty, "Layer");
        button.ClearValue(ForegroundProperty);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        Apply.IsEnabled = RemoveUnused.IsEnabled = recording == null && Value.Valid;
        if (recording != null)
            Message.Text = L("按 Esc 取消录入，按 Delete 清除当前组合键。", "Press Esc to cancel or Delete to clear this shortcut.");
        else if (Value.Conflict() is { } conflict)
        {
            var names = string.Join(" / ", Features.All.Where(f => Value.Enabled(f) && Value.KeysFor(f).Contains(conflict)).Take(3).Select(Label));
            Message.Text = L($"{conflict} 重复，请修改快捷键。", $"{conflict} conflicts. Change a shortcut. ") + names;
        }
        else Message.Text = Value.Valid ? "" : L("快捷键无效，请检查后重试。", "Check the shortcut assignments.");
    }

    private void SetKey(Feature feature, int index, Chord? key)
    {
        recording = null;
        var keys = Value.KeysFor(feature).ToList();
        if (index < keys.Count) keys.RemoveAt(index);
        if (key.HasValue) keys.Insert(index, key.Value);
        Value = Value.WithKeys(feature, keys.ToArray());
        BuildRows();
        if (IsVisible)
        {
            var row = Rows.Children.Cast<DockPanel>().Single(r => Equals(r.Tag, feature));
            if (!row.IsVisible) { Filter.Focus(); return; }
            var lines = row.Children.OfType<StackPanel>().First().Children;
            var line = (StackPanel)lines[Math.Min(index, lines.Count - 1)];
            line.Children[0].Focus();
        }
    }

    internal bool Record(Key key, ModifierKeys modifiers)
    {
        if (recording == null) return false;
        if (key == Key.Escape) { StopRecording(); return true; }
        if (key == Key.Tab || (key == Key.F4 && modifiers == ModifierKeys.Alt))
        {
            StopRecording();
            return false;
        }
        if (key == Key.Delete && modifiers == ModifierKeys.None)
        {
            if (slot < Value.KeysFor(action).Length) SetKey(action, slot, null);
            else StopRecording();
            return true;
        }
        if (key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift)
            return true;
        var chord = new Chord(key, modifiers);
        if (KeyMap.Reserved(chord, action))
        {
            Message.Text = L($"{chord} 是保留键，请换一个组合键。", $"{chord} is reserved. Choose another shortcut.");
            return true;
        }
        if (!chord.Valid)
        {
            Message.Text = L("请用 Ctrl 或 Alt 加字母、数字或 F1–F24（F12 除外）。",
                "Use Ctrl or Alt with a letter, number or F1–F24 (except F12).");
            return true;
        }
        SetKey(action, slot, chord);
        return true;
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Record(key, Keyboard.Modifiers)) e.Handled = true;
        else if (key == Key.Escape)
        {
            e.Handled = true;
            if (Filter.Text.Length > 0) Filter.Clear();
            else Close();
        }
    }

    internal bool TryApply(bool toggleRemoval = false)
    {
        if (!Apply.IsEnabled) return false;
        var proposed = toggleRemoval ? Value.WithRemoval(!Value.Removed) : Value;
        if (proposed.Conflict() is { } key)
        {
            Message.Text = L($"恢复后 {key} 将重复，请先在快捷键页修改。", $"Restoring would duplicate {key}. Reassign it in Shortcuts first.");
            if (IsVisible) Confirmation.Notify(this, style, Message.Text);
            return false;
        }
        if (proposed.Removed && (!initial.Removed || initial.Pins.Any(f => !proposed.Enabled(f))) &&
            !Confirmation.Ask(this, style, L("这样会移除所有‘常用功能’以外的所有功能哦",
                "This will remove all features outside Favorites."), L("移除不常用", "Remove unused"))) return false;
        string? failure = apply(proposed);
        Message.Text = failure ?? "";
        if (failure == null) Value = proposed;
        else if (IsVisible) Confirmation.Notify(this, style, failure);
        return failure == null;
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (TryApply(sender == RemoveUnused)) DialogResult = true;
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void FilterChanged(object sender, TextChangedEventArgs e)
    {
        UpdateFilter();
        ListScroll.ScrollToTop();
    }

    private void ClearFilterClick(object sender, RoutedEventArgs e)
    {
        Filter.Clear();
        Filter.Focus();
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        StopRecording();
        Value = favorites
            ? Value.WithPins(KeyMap.Default.Pins) with { HomeOrder = null, HeaderOrder = null }
            : KeyMap.Default.WithPins(Value.Pins).WithRemoval(Value.Removed) with
                { HomeOrder = Value.HomeOrder, HeaderOrder = Value.HeaderOrder };
        Filter.Clear();
        BuildRows();
        ListScroll.ScrollToTop();
    }

    private void ClearPinsClick(object sender, RoutedEventArgs e)
    {
        Value = Value.WithPins(Array.Empty<Feature>());
        BuildRows();
    }

    private void PageClick(object sender, RoutedEventArgs e) => SelectPage(sender == PinsPage);
    private void CancelClick(object sender, RoutedEventArgs e) => Close();
}
