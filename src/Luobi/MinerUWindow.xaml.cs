using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace Luobi;

internal partial class MinerUWindow : Window
{
    private readonly Appearance style;
    private CancellationTokenSource? operation;
    private bool closed;
    private string? markdown;
    internal string? Result { get; private set; }

    internal MinerUWindow(Appearance style)
    {
        this.style = style;
        InitializeComponent();
        Palette.Apply(this, style);
        Title = Heading.Text = L("MinerU 文档解析", "MinerU document parser");
        Notice.Text = L("确认后，文件或链接将发送至 MinerU 云端解析。请仅提交有权分享的文档。左助不会保存密钥。",
            "After confirmation, MinerU receives the file or link for cloud processing. Only share authorized documents. Lefty does not save your key.");
        SourceLabel.Text = L("本地文件或 HTTPS 链接", "Local file or HTTPS link");
        Browse.Content = L("选择文件", "Browse");
        KeyLabel.Text = L("MinerU API 密钥", "MinerU API key");
        ApiKey.Password = Program.MinerUToken ?? "";
        Parse.Content = L("解析文档", "Parse document");
        Stop.Content = L("停止", "Stop");
        PreviewLabel.Text = L("Markdown 预览", "Markdown preview");
        CopyButton.Content = L("复制", "Copy");
        Insert.Content = L("插入草稿", "Insert into draft");
        Dismiss.Content = L("关闭", "Close");
        SourceBox.TextChanged += (_, _) =>
        {
            SetPreview(null);
            Message.Text = "";
        };
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxWidth = area.Width;
            MaxHeight = area.Height;
        };
        Loaded += (_, _) => SourceBox.Focus();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closed += (_, _) =>
        {
            closed = true;
            operation?.Cancel();
            ApiKey.Clear();
        };
    }

    private string L(string zh, string en) => style.English ? en : zh;

    private void BrowseClick(object sender, RoutedEventArgs e)
    {
        if (operation != null) return;
        var picker = new OpenFileDialog { Title = L("选择文档", "Choose a document"), AddToRecent = false };
        try
        {
            if (picker.ShowDialog(this) == true) SourceBox.Text = picker.FileName;
        }
        catch (Exception) { Message.Text = Error("file"); }
    }

    private void SetPreview(string? text)
    {
        markdown = text;
        PreviewBox.Text = text ?? "";
        CopyButton.IsEnabled = Insert.IsEnabled = text != null;
        Parse.IsEnabled = text == null && operation == null;
    }

    private async void ParseClick(object sender, RoutedEventArgs e) =>
        await ParseAsync((source, token, progress, cancellation) =>
            new MinerUClient().ParseAsync(source, token, progress, cancellation));

    internal async Task ParseAsync(Func<string, string, IProgress<string>, CancellationToken, Task<string>> parse)
    {
        if (closed || operation != null || markdown != null) return;
        string source = SourceBox.Text.Trim();
        bool url = Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.Host.Length > 0 && uri.UserInfo.Length == 0;
        // Check syntax only. Even File.Exists may contact a mapped drive.
        if (!url && !(source.Length >= 3 && char.IsAsciiLetter(source[0]) && source[1] == ':' && Path.IsPathFullyQualified(source)))
        {
            Message.Text = Error("file");
            SourceBox.Focus();
            return;
        }
        string key = ApiKey.Password.Trim();
        if (key.Length == 0)
        {
            Message.Text = Error("auth");
            ApiKey.Focus();
            return;
        }
        using var active = new CancellationTokenSource();
        operation = active;
        try
        {
            string warning = url
                ? L("将此链接发送给 MinerU，在云端获取并解析文档？", "Send this link to MinerU to fetch and parse the document in the cloud?")
                : L("将选中的文件上传至 MinerU 云端解析？", "Upload the selected file to MinerU for cloud processing?");
            if (!Confirmation.Ask(this, style, warning, L("确认发送", "Send")) || closed) return;
            SourceBox.IsEnabled = Browse.IsEnabled = ApiKey.IsEnabled = Parse.IsEnabled = false;
            Stop.IsEnabled = Meter.IsIndeterminate = true;
            Meter.Visibility = Stop.Visibility = Visibility.Visible;
            Message.Text = L("正在提交…", "Submitting…");
            var progress = new Progress<string>(stage =>
            {
                if (closed || operation != active || active.IsCancellationRequested) return;
                Message.Text = stage switch
                {
                    "uploading" => L("正在上传…", "Uploading…"),
                    "queued" => L("正在排队…", "Queued…"),
                    "downloading" => L("正在获取结果…", "Downloading results…"),
                    _ => L("正在解析…", "Parsing…")
                };
            });
            string text = await parse(source, key, progress, active.Token);
            active.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("result");
            SetPreview(text);
            Message.Text = L("已完成，请预览后插入草稿。", "Done. Review the preview before inserting.");
        }
        catch (Exception ex)
        {
            if (!closed) Message.Text = active.IsCancellationRequested
                ? L("已停止等待。云端任务可能仍在运行，请勿重复提交。", "Stopped waiting. The cloud job may still be running. Avoid resubmitting.")
                : Error(ex is InvalidDataException ? ex.Message : "network");
        }
        finally
        {
            operation = null;
            if (!closed)
            {
                Meter.IsIndeterminate = false;
                Meter.Visibility = Stop.Visibility = Visibility.Collapsed;
                SourceBox.IsEnabled = Browse.IsEnabled = ApiKey.IsEnabled = true;
                Parse.IsEnabled = markdown == null;
            }
        }
    }

    private string Error(string code) => code switch
    {
        "auth" => L("请检查 MinerU API 密钥。", "Check your MinerU API key."),
        "file" => L("请选择受支持的本地文件或输入有效的 HTTPS 链接。", "Choose a supported local file or enter a valid HTTPS link."),
        "failed" => L("MinerU 未能解析该文档。", "MinerU could not parse the document."),
        "timeout" => L("等待超时，请先在 MinerU 核对任务状态。", "Timed out. Check the job in MinerU before retrying."),
        "result" => L("未收到可用的 Markdown 结果。", "No usable Markdown was returned."),
        _ => L("连接失败，请先在 MinerU 核对任务状态。", "Connection failed. Check the job in MinerU before retrying.")
    };

    private void StopClick(object sender, RoutedEventArgs e)
    {
        Stop.IsEnabled = false;
        operation?.Cancel();
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        if (markdown == null || Program.Testing) return;
        try
        {
            Clipboard.SetText(markdown);
            Message.Text = L("已复制 Markdown。", "Markdown copied.");
        }
        catch (Exception) { Message.Text = L("剪贴板正忙，请重试。", "Clipboard unavailable. Try again."); }
    }

    private void InsertClick(object sender, RoutedEventArgs e)
    {
        if (closed || markdown == null || operation != null) return;
        Result = markdown;
        DialogResult = true;
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
