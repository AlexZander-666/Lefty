using System;
using System.Collections.Generic;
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
    private KeyMap initial;
    private Chord? warnedConflict;
    private bool favorites;
    private Button? recording;
    private string previous = "", previousName = "";
    private Feature action;
    internal KeyMap Value { get; private set; }
    private readonly Dictionary<Feature, ContextMenu> featureMenus = new();
    internal event Action<Feature>? RenameRequested;
    internal Appearance CurrentStyle => style;

    internal ShortcutEditor(Appearance style, KeyMap initial, Func<KeyMap, string?> apply, bool favorites = false)
    {
        this.apply = apply;
        this.style = style;
        this.initial = Value = initial;
        InitializeComponent();
        WheelScroll.Attach(ListScroll);
        Footer.SizeChanged += (_, _) => FitActions();
        Palette.Apply(this, style);
        UpdateTabs();
        Reset.Content = L("恢复默认", "Reset to defaults");
        ClearPins.Content = L("清空常用", "Clear favorites");
        SymbolButtons.Show(Reset, "↺");
        SymbolButtons.Show(ClearPins, "☆");
        SymbolButtons.Show(ClearFilter, "×", L("清除搜索", "Clear search"));
        SymbolButtons.Show(Cancel, "×");
        SymbolButtons.Show(Apply, "✓");
        Prompt.Text = L("搜新名、原名或快捷键", "Search names or hotkeys");
        AutomationProperties.SetName(Filter, Prompt.Text);
        NoResults.Text = L("没有找到匹配的功能。", "No matching actions.");
        EnableRowSelection();
        SelectPage(favorites);
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxHeight = area.Height;
            MaxWidth = area.Width;
        };
        Deactivated += (_, _) => { StopRecording(); EndSelection(); };
        Closed += (_, _) => EndSelection();
    }

    private string L(string zh, string en) => style.English ? en : zh;
    private string Label(Feature feature) => Value.Label(feature, style.English);
    private string Details(Feature feature) =>
        Features.Description(feature, style.English) + " · " + Features.Scope(feature, style.English);

    private ContextMenu OptionsFor(Feature feature)
    {
        if (!featureMenus.TryGetValue(feature, out var menu))
        {
            menu = FeatureMenu.Create(style, feature, (f, command) =>
            {
                if (command == FeatureEdit.Shortcut) RecordShortcut(f);
                else RenameRequested?.Invoke(f);
            });
            featureMenus.Add(feature, menu);
        }
        return menu;
    }

    private void UpdateTabs()
    {
        KeysPage.Content = Label(Feature.Shortcuts);
        PinsPage.Content = Label(Feature.Favorites);
        FeatureIcons.Apply(KeysPage, Feature.Shortcuts, (string)KeysPage.Content, Details(Feature.Shortcuts), "");
        FeatureIcons.Apply(PinsPage, Feature.Favorites, (string)PinsPage.Content, Details(Feature.Favorites), "");
        KeysPage.ContextMenu = OptionsFor(Feature.Shortcuts);
        PinsPage.ContextMenu = OptionsFor(Feature.Favorites);
        Title = (string)(favorites ? PinsPage : KeysPage).Content;
    }

    internal void SyncNames(KeyMap current)
    {
        // Rename has its own Save button. Cancelling unrelated key edits must not undo it.
        StopRecording();
        initial = initial with { ChineseLabels = current.ChineseLabels, EnglishLabels = current.EnglishLabels };
        Value = Value with { ChineseLabels = current.ChineseLabels, EnglishLabels = current.EnglishLabels };
        UpdateTabs();
        BuildRows();
    }

    internal void RecordShortcut(Feature feature)
    {
        if (!Features.Available(feature)) return;
        StopRecording();
        RevealPage(false);
        Filter.Clear();
        var row = FeatureRows.Single(r => Equals(r.Tag, feature));
        var key = row.Children.OfType<StackPanel>().Single().Children.OfType<Button>().Single(b => b.Tag is "bind0");
        key.Focus();
        BeginRecording(key, feature);
    }

    internal void RevealPage(bool showPins)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (favorites != showPins) SelectPage(showPins);
        Activate();
    }

    internal void RestoreHomeDefaults(KeyMap latest)
    {
        EndSelection();
        StopRecording();
        initial = latest;
        Value = Value.RestoreHomeDefaults();
        BuildRows();
        ListScroll.ScrollToTop();
    }

    internal void SyncLayout(KeyMap latest)
    {
        // Home drags commit immediately. Merge only those changes into the pending
        // settings so neither Apply nor Cancel can undo a move made on Home.
        var before = initial;
        initial = latest;
        var pins = Value.Pins.Except(before.Pins.Except(latest.Pins)).Union(latest.Pins.Except(before.Pins)).ToArray();
        Value = Value with
        {
            HeaderOrder = latest.HeaderOrder == before.HeaderOrder ? Value.HeaderOrder : latest.HeaderOrder,
            HomeOrder = latest.HomeOrder == before.HomeOrder ? Value.HomeOrder : latest.HomeOrder,
            MoreOrder = latest.MoreOrder == before.MoreOrder ? Value.MoreOrder : latest.MoreOrder,
            IconPositions = latest.IconPositions == before.IconPositions ? Value.IconPositions : latest.IconPositions,
            InHeader = latest.InHeader == before.InHeader ? Value.InHeader : latest.InHeader,
            InMore = latest.InMore == before.InMore ? Value.InMore : latest.InMore,
            FromMore = latest.FromMore == before.FromMore ? Value.FromMore : latest.FromMore,
            KeptInMore = latest.KeptInMore
        };
        if (latest.Pins.SequenceEqual(before.Pins)) return;
        Value = Value.WithPins(pins);
        if (favorites) BuildRows();
    }

    internal void RestoreFeature(Feature feature)
    {
        Value = Value.ChangePin(feature, true);
        Filter.Clear();
        BuildRows();
    }

    private void SelectPage(bool showPins)
    {
        EndSelection();
        StopRecording();
        favorites = showPins;
        foreach (var page in new[] { KeysPage, PinsPage })
        {
            bool active = (page == PinsPage) == favorites;
            page.SetResourceReference(BackgroundProperty, active ? "Accent" : "Paper");
            page.SetResourceReference(ForegroundProperty, active ? "OnAccent" : "Secondary");
            if (active) Title = (string)page.Content;
        }
        PinActions.Visibility = favorites ? Visibility.Visible : Visibility.Collapsed;
        FitActions();
        RemoveUnused.Content = Value.Removed ? L("恢复全部功能", "Restore all features") : L("移除不常用", "Remove unused");
        SymbolButtons.Show(RemoveUnused, Value.Removed ? "↩" : "🗑");
        var gestures = L("Shift 连选，Ctrl 点选或取消，Ctrl+Shift 追加范围，单击退出多选。",
            "Shift selects a range. Ctrl toggles a row. Ctrl+Shift adds a range. Click without modifiers to exit selection.");
        SelectedCount.ToolTip = gestures;
        AutomationProperties.SetHelpText(DoneSelecting,gestures);
        AutomationProperties.SetHelpText(KeysPage, L("点组合键替换，点 × 清除。按住左键划过功能名可多选，松开后拖动选中项排序。",
            "Select an action to set or replace its shortcut. Use × to clear it. Drag across names to select rows. Release and drag the selection to reorder. ") + gestures);
        AutomationProperties.SetHelpText(PinsPage, L("标星后独立工具显示在首页，取消标星则收进更多。按住左键划过功能名可多选，松开后拖动选中项跨线换组。",
            "Star standalone tools to show them on Home. Unstar to move them to More. Drag across names to select rows. Release and drag the selection across the divider to move it. ") + gestures);
        Filter.Clear();
        BuildRows();
        ListScroll.ScrollToTop();
    }

    private void FitActions()
    {
        bool compact = favorites && Footer.ActualWidth < 220;
        Grid.SetColumnSpan(PinActions, compact ? 2 : 1);
        Grid.SetColumn(DialogActions, compact ? 0 : 1);
        Grid.SetColumnSpan(DialogActions, compact ? 2 : 1);
        Grid.SetRow(DialogActions, compact ? 1 : 0);
        DialogActions.Margin = compact ? new Thickness(0, 6, 0, 0) : new Thickness();
    }

    private void BuildRows()
    {
        CancelGesture();
        Rows.Children.Clear();
        var pins = Value.Pins;
        ClearPins.IsEnabled = pins.Length != 0;
        var conflict = Value.Conflict();
        if (favorites)
        {
            Rows.Children.Add(favoriteGroup);
            foreach (var feature in pins) AddFavorite(feature, pins);
            Rows.Children.Add(otherGroup);
            foreach (var feature in Ordered(Value.FavoriteOrder).Where(Features.CanPin).Except(pins))
                AddFavorite(feature, pins);
        }
        else
        {
            foreach (var feature in Ordered(Value.ShortcutOrder)) AddShortcut(feature, conflict);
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
        string scope = Details(feature);
        if (initial.Removed)
        {
            if (!initial.Enabled(feature))
                scope += index < 0 ? L(" · 已移除，点星标恢复", " · Removed, star to restore") : L(" · 待恢复", " · Will restore");
            else if (!Value.Enabled(feature))
                scope += L(" · 待移除", " · Will remove");
        }
        string keys = Value.Hint(feature);
        var star = ActionButton("pin", index >= 0 ? "★" : "☆",
            (index >= 0 ? L("移出常用 · ", "Remove from favorites · ") : L("加入常用 · ", "Add to favorites · ")) + label);
        star.FontSize = 18;
        star.MinHeight = 36;
        star.SetResourceReference(ForegroundProperty, index >= 0 ? "Accent" : "Secondary");
        AutomationProperties.SetAcceleratorKey(star, keys);
        AutomationProperties.SetHelpText(star, scope);
        star.Click += (_, _) =>
        {
            bool keyboard = !star.IsMouseOver;
            Value = Value.ChangePin(feature, index < 0);
            BuildRows();
            if (IsVisible && keyboard)
            {
                var updated = FeatureRows.Single(r => Equals(r.Tag, feature));
                updated.Children.OfType<Button>().Single(b => b.Tag is "pin").Focus();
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
                    HomeOrder = Value.HomeOrder == null ? null : ordered.Union(Value.HomeOrder).ToArray(),
                    HeaderOrder = Value.HeaderOrder == null ? null : ordered.Union(Value.HeaderOrder).ToArray()
                };
                BuildRows();
                if (!IsVisible) return;
                var moved = FeatureRows.Single(r => Equals(r.Tag, feature));
                var arrow = moved.Children.OfType<Button>().Single(b => Equals(b.Tag, direction == 1 ? "down" : "up"));
                if (arrow.IsEnabled) arrow.Focus();
                else moved.Children.OfType<Button>().Single(b => b.Tag is "pin").Focus();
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
        row.Children.Add(star);
        row.Children.Add(Description(feature, label, scope, keys.Length == 0 ? null : keys));
        AddSelectableRow(row);
    }

    private void AddShortcut(Feature feature, Chord? conflict)
    {
        var row = new DockPanel { Tag = feature, Margin = new Thickness(8, 5, 6, 5) };
        string name = Label(feature);
        var keys = Value.KeysFor(feature);
        var choices = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(choices, Dock.Right);
        row.Children.Add(choices);
        string text = keys.Length == 0 ? L("设置快捷键", "Assign") : keys[0].ToString();
        var key = ActionButton("bind0", text, name + " · " + text);
        if (keys.Length == 0) SymbolButtons.Show(key, "⌨", (string)key.ToolTip);
        key.Click += (_, _) => BeginRecording(key, feature);
        key.LostKeyboardFocus += (_, _) => { if (recording == key) StopRecording(); };
        key.MinWidth = 92;
        key.Margin = new Thickness(0, 2, 0, 2);
        key.SetResourceReference(BackgroundProperty, "Layer");
        if (keys.Length > 0 && keys[0] == conflict)
        {
            key.Content = "!  " + text;
            key.FontWeight = FontWeights.Bold;
        }
        choices.Children.Add(key);
        if (keys.Length > 0)
        {
            var remove = ActionButton("remove0", "×", L("清除快捷键 · ", "Clear shortcut · ") + name + " · " + text,
                () => SetKey(feature, null));
            SymbolButtons.Show(remove, "×", (string)remove.ToolTip);
            remove.SetResourceReference(ForegroundProperty, "Secondary");
            choices.Children.Add(remove);
        }
        string details = Details(feature);
        if (!Value.Enabled(feature))
            details += L($" · 已移除，去「{Label(Feature.Favorites)}」恢复", $" · Removed, restore in {Label(Feature.Favorites)}");
        AutomationProperties.SetHelpText(key, details);
        var description = Description(feature, name, details);
        if (text.Length > 12)
        {
            // Keep a long chord intact without shrinking the adjacent name.
            DockPanel.SetDock(description, Dock.Top);
            row.Children.Insert(0, description);
        }
        else row.Children.Add(description);
        AddSelectableRow(row);
    }

    private static DockPanel Description(Feature feature, string name, string details, string? chord = null)
    {
        var row = new DockPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Background = System.Windows.Media.Brushes.Transparent
        };
        AutomationProperties.SetName(row, name);
        AutomationProperties.SetHelpText(row, details);
        var symbol = new System.Windows.Shapes.Path
        {
            Data = FeatureIcons.For(feature), StrokeThickness = 1.7, Width = 24, Height = 24,
            StrokeStartLineCap = System.Windows.Media.PenLineCap.Round, StrokeEndLineCap = System.Windows.Media.PenLineCap.Round,
            StrokeLineJoin = System.Windows.Media.PenLineJoin.Round, Margin = new Thickness(0, 1, 9, 1),
            LayoutTransform = new System.Windows.Media.ScaleTransform(.8, .8)
        };
        symbol.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Ink");
        row.Children.Add(symbol);
        var info = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock
        {
            Text = name, TextWrapping = TextWrapping.NoWrap, FontSize = 14, FontWeight = FontWeights.SemiBold
        };
        info.Children.Add(new Viewbox
        {
            StretchDirection = StretchDirection.DownOnly, Child = title, Margin = new Thickness(0, 0, 8, 0)
        });
        if (chord != null)
        {
            info.Children.Add(new TextBlock
            {
                Text = chord, ToolTip = chord, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        row.Children.Add(info);
        return row;
    }

    private void UpdateFilter()
    {
        string query = Filter.Text.Trim();
        bool Matches(string text) => text.Contains(query, StringComparison.OrdinalIgnoreCase);
        bool Alias(Feature feature) => feature switch
        {
            Feature.Favorites => Matches("常用功能") || Matches("Favorites") || Matches("Features"),
            Feature.Shortcuts => Matches("快捷键") || Matches("Keyboard shortcuts"),
            Feature.Voice => Matches("语音转文字") || Matches("语音输入") || Matches("开始或结束听写") ||
                Matches("动嘴不动手") || Matches("Speech to text"),
            Feature.Translate => Matches("翻译") || Matches("中英互译") || Matches("说人话") || Matches("Translation"),
            Feature.FileSearch => Matches("查找文件") || Matches("上哪儿找去") || Matches("文件去哪了") || Matches("File search"),
            Feature.Entry => Matches("随手一记") || Matches("Quick entry"),
            Feature.Recent => Matches("刚写了啥") || Matches("最近快写"),
            Feature.Save => Matches("存好顺便抄") || Matches("Save & Copy"),
            Feature.Desk => Matches("开工收工") || Matches("Clock In / Out"),
            Feature.Appearance => Matches("语音与主题") || Matches("换身行头"),
            Feature.StartTyping => Matches("替我敲"),
            Feature.Scan => Matches("咔嚓") || Matches("薅文字") || Matches("取词") || Matches("OCR") || Matches("Grab Text"),
            Feature.Pin => Matches("钉住它"),
            Feature.VoiceSettings => Matches("调调嗓子") || Matches("Mic Check"),
            Feature.Tutorial => Matches("带我飞") || Matches("Show Me Around"),
            Feature.CopyNote => Matches("抄这条") || Matches("Copy This One"),
            Feature.Avatar => Matches("摸鱼搭子") || Matches("Desk Buddy") || Matches("左撇子") || Matches("像素"),
            Feature.ClearRecent => Matches("忘个精光") || Matches("Wipe the Slate"),
            _ => false
        };
        Prompt.Visibility = Filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearFilter.Visibility = Filter.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        int count = 0;
        foreach (var row in FeatureRows)
        {
            var feature = (Feature)row.Tag;
            bool visible = query.Length == 0 || Matches(Value.Label(feature, false)) || Matches(Value.Label(feature, true))
                || Matches(Features.DefaultName(feature, false)) || Matches(Features.DefaultName(feature, true))
                || Matches(Features.Description(feature, false)) || Matches(Features.Description(feature, true))
                || Alias(feature) || Matches(Features.Scope(feature, false)) || Matches(Features.Scope(feature, true))
                || Value.KeysFor(feature).Any(key => Matches(key.ToString()));
            row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible) count++;
        }
        NoResults.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateGroups(count);
        ShowRowSelection();
    }

    private void BeginRecording(Button button, Feature feature)
    {
        EndSelection();
        bool cancel = recording == button;
        StopRecording();
        if (cancel) return;
        (recording, action, previous) = (button, feature, (string)button.Content);
        previousName = AutomationProperties.GetName(button);
        button.ClearValue(ContentControl.ContentTemplateProperty);
        button.Content = L("按下组合键…", "Press keys…");
        button.ToolTip = Label(feature) + " · " + button.Content;
        AutomationProperties.SetName(button, (string)button.ToolTip);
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
        button.ToolTip = previousName;
        AutomationProperties.SetName(button, previousName);
        if (Value.KeysFor(action).Length == 0) SymbolButtons.Show(button, "⌨", previousName);
        button.SetResourceReference(BackgroundProperty, "Layer");
        button.ClearValue(ForegroundProperty);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        Apply.IsEnabled = RemoveUnused.IsEnabled = recording == null && Value.Valid;
        if (recording != null) Message.Text = "";
        else if (Value.Conflict() is { } conflict)
        {
            var names = string.Join(" / ", Features.All.Where(f => Value.Enabled(f) && Value.KeysFor(f).Contains(conflict)).Take(3).Select(Label));
            Message.Text = L($"{conflict} 重复，请修改快捷键。", $"{conflict} conflicts. Change a shortcut. ") + names;
            if (!Features.TranslationAvailable && Value.KeysFor(Feature.Translate).Contains(conflict))
                Message.Text = L($"{conflict} 已由完整版的翻译功能使用，请换一个快捷键。",
                    $"{conflict} is used for translation in the full edition. Choose a different key.");
        }
        else Message.Text = Value.Valid ? "" : L("快捷键无效，请检查后重试。", "Check the shortcut assignments.");
    }

    private void SetKey(Feature feature, Chord? key)
    {
        recording = null;
        Value = Value.WithKeys(feature, key.HasValue ? [key.Value] : []);
        BuildRows();
        if (IsVisible)
        {
            var row = FeatureRows.Single(r => Equals(r.Tag, feature));
            if (!row.IsVisible) { Filter.Focus(); return; }
            row.Children.OfType<StackPanel>().Single().Children[0].Focus();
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
            if (Value.KeysFor(action).Length != 0) SetKey(action, null);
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
            Message.Text = L("请用 Ctrl 或 Alt 加字母、数字、空格或 F1–F24（F12 除外）。",
                "Use Ctrl or Alt with a letter, number, Space or F1–F24 (except F12).");
            return true;
        }
        SetKey(action, chord);
        return true;
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Record(key, Keyboard.Modifiers)) e.Handled = true;
        else if (key == Key.Escape)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (selectedRows.Count != 0 || pressedRow != null) EndSelection();
            else if (Filter.Text.Length > 0) Filter.Clear();
            else CancelClick(sender, e);
        }
    }

    internal bool TryApply(bool toggleRemoval = false)
    {
        if (!Apply.IsEnabled) return false;
        var proposed = toggleRemoval ? Value.WithRemoval(!Value.Removed) : Value;
        if (proposed.Conflict() is { } key)
        {
            string tab = Label(Feature.Shortcuts);
            Message.Text = L($"恢复后 {key} 将重复，请先在「{tab}」中修改。", $"Restoring would duplicate {key}. Reassign it in {tab} first.");
            if (IsVisible) Confirmation.Notify(this, style, Message.Text);
            return false;
        }
        if (proposed.Removed && (!initial.Removed || Features.All.Any(f => initial.Enabled(f) && !proposed.Enabled(f))))
        {
            var required = string.Join(L("、", ", "), proposed.Pins.Except(Value.Pins).Select(Label));
            string notice = required.Length == 0 ? "" :
                L($"为保持常用功能可用，将一并标星「{required}」。\n", $"Your favorites also need {required}. These tools will be starred too.\n");
            notice += proposed.KeptInMore is { Length: > 0 }
                ? L("已拖入更多的功能会保留。本次移除的功能和快捷键会停用，并卸载对应独立组件。是否继续？",
                    "Tools dragged into More will stay available. Disable the newly removed tools and shortcuts and uninstall their separate components?")
                : L("未标星的功能和快捷键会停用，并卸载对应独立组件。是否继续？",
                    "Unstarred features and shortcuts will be disabled and their separate components uninstalled. Continue?");
            if (!Confirmation.Ask(this, style, notice, L("移除不常用", "Remove unused"))) return false;
        }
        string? failure = apply(proposed);
        Message.Text = failure ?? "";
        if (failure == null) Value = proposed;
        else if (IsVisible) Confirmation.Notify(this, style, failure);
        return failure == null;
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (TryApply(sender == RemoveUnused)) Close();
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || e.Handled) return;
        e.Handled = true;
        DragMove();
    }

    private void FilterChanged(object sender, TextChangedEventArgs e)
    {
        // UpdateFilter refreshes every row after applying the new visibility.
        CancelGesture();
        selectedRows.Clear();
        selectionAnchor = null;
        UpdateFilter();
        ListScroll.ScrollToTop();
    }

    private void ClearFilterClick(object sender, RoutedEventArgs e)
    {
        Filter.Clear();
        Filter.Focus();
    }

    private KeyMap ResetKeys()
    {
        var reset = KeyMap.Default with
        {
            ChineseLabels = Value.ChineseLabels, EnglishLabels = Value.EnglishLabels,
            Favorites = Value.Favorites, Removed = Value.Removed,
            HomeOrder = Value.HomeOrder, HeaderOrder = Value.HeaderOrder, IconPositions = Value.IconPositions,
            InMore = Value.InMore, FromMore = Value.FromMore, InHeader = Value.InHeader, FavoriteOrder = Value.FavoriteOrder,
            KeptInMore = Value.KeptInMore, MoreOrder = Value.MoreOrder
        };
        if (Features.TranslationAvailable) return reset;
        reset = reset with { ShortcutOrder = KeepTranslationSlot(Value.ShortcutOrder, null) };
        if (Value.Bindings == null || !Value.Bindings.TryGetValue(Feature.Translate, out var parked)) return reset;
        reset = reset.WithKeys(Feature.Translate, parked);
        // A Full user may have reassigned several keys in a chain to make
        // room for translation. Preserve only the displaced commands.
        var kept = new HashSet<Feature> { Feature.Translate };
        while (reset.Conflict() is { } chord)
        {
            var owner = Features.All.FirstOrDefault(f => !kept.Contains(f) && reset.Enabled(f) &&
                reset.KeysFor(f).Contains(chord), Feature.Translate);
            if (!kept.Add(owner)) break; // An unresolved edit stays visible as a conflict.
            reset = reset.WithKeys(owner, Value.KeysFor(owner));
        }
        return reset;
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        EndSelection();
        StopRecording();
        Value = favorites
            ? Value.WithPins(KeyMap.Default.Pins).ResetLayout() with { FavoriteOrder = KeepTranslationSlot(Value.FavoriteOrder, null) }
            : ResetKeys();
        Filter.Clear();
        BuildRows();
        ListScroll.ScrollToTop();
    }

    private void ClearPinsClick(object sender, RoutedEventArgs e)
    {
        EndSelection();
        Value = Value.WithPins(Array.Empty<Feature>());
        BuildRows();
    }

    private void PageClick(object sender, RoutedEventArgs e) => SelectPage(sender == PinsPage);
    private void CancelClick(object sender, RoutedEventArgs e) { Value = initial; Close(); }
}
