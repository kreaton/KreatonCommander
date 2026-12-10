using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KreatonCommander.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace KreatonCommander.Viewer;

/// <summary>Lister-style viewer (F3): text, Markdown, hex and image modes.</summary>
public partial class ViewerWindow : Window
{
    private enum Mode { Text, Markdown, Hex, Image }

    private const int MaxTextBytes = 10 * 1024 * 1024;
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".tif", ".tiff", ".webp", ".jxr", ".wdp", ".heic", ".heif", ".hif" };

    /// <summary>Decoded by Windows only with Microsoft's free HEIF Image Extensions (Microsoft Store).</summary>
    private static readonly HashSet<string> HeifExtensions = new(StringComparer.OrdinalIgnoreCase) { ".heic", ".heif", ".hif" };

    private string _path = "";
    private long _length;
    private byte[] _bytes = [];
    private bool _truncated;
    private bool _isImage;
    private bool _hexOpen;
    private Mode _mode;
    private string _encodingKey = "auto";
    private string _encodingName = "";
    private string _imageInfo = "";
    private bool _isMarkdown;
    private WebView2? _web;
    private Task<WebView2>? _webReady;
    private FindHighlighter? _highlighter;

    public ViewerWindow(string path)
    {
        InitializeComponent();
        HexViewer.ScrollBar = HexScroll;
        CheckEncodingMenu();
        LoadFile(path);
        TextView.Loaded += (_, _) =>
        {
            if (_highlighter != null || AdornerLayer.GetAdornerLayer(TextView) is not { } layer) return;
            _highlighter = new FindHighlighter(TextView);
            layer.Add(_highlighter);
            UpdateHighlights();
        };
    }

    private void LoadFile(string path)
    {
        HexViewer.Close();
        _hexOpen = false;
        _path = path;
        Title = $"Viewer - {path}";
        TextView.Clear();
        ImageView.Source = null;
        _imageInfo = "";

        try
        {
            _length = new FileInfo(path).Length;
            _isImage = ImageExtensions.Contains(Path.GetExtension(path));
            MenuImage.IsEnabled = _isImage;
            _isMarkdown = MarkdownPage.IsMarkdown(path);
            MenuMarkdown.IsEnabled = _isMarkdown;

            if (_isImage && TryLoadImage())
            {
                _bytes = [];
                SetMode(Mode.Image);
                return;
            }
            if (_isImage && HeifExtensions.Contains(Path.GetExtension(path)))
            {
                // Without the codec Windows can't decode it; say why instead of showing bytes
                _bytes = [];
                MenuImage.IsEnabled = false;
                TextView.Text = "This HEIC/HEIF picture can't be shown: Windows needs Microsoft's free " +
                                "\"HEIF Image Extensions\" (and \"HEVC Video Extensions\") from the Microsoft Store to read it.\n\n" +
                                "Install them, then open the picture again.";
                SetMode(Mode.Text, decode: false);
                return;
            }

            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int count = (int)Math.Min(_length, MaxTextBytes);
                _bytes = new byte[count];
                fs.ReadAtLeast(_bytes, count, throwOnEndOfStream: false);
            }
            _truncated = _length > MaxTextBytes;
            SetMode(LooksBinary(_bytes) ? Mode.Hex : _isMarkdown ? Mode.Markdown : Mode.Text);
        }
        catch (Exception ex)
        {
            TextView.Text = $"Cannot open file:\n{ex.Message}";
            SetMode(Mode.Text, decode: false);
        }
    }

    private bool TryLoadImage()
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.UriSource = new Uri(_path);
            bmp.EndInit();
            bmp.Freeze();
            ImageView.Source = bmp;
            _imageInfo = $"{bmp.PixelWidth} x {bmp.PixelHeight} px";
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool LooksBinary(byte[] bytes)
    {
        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            return false; // UTF-16 text
        int n = Math.Min(bytes.Length, 8192);
        for (int i = 0; i < n; i++)
            if (bytes[i] == 0) return true;
        return false;
    }

    private void SetMode(Mode mode, bool decode = true)
    {
        if (mode == Mode.Image && ImageView.Source == null) return;
        if (mode == Mode.Markdown && !_isMarkdown) return;
        _mode = mode;
        TextView.Visibility = mode == Mode.Text ? Visibility.Visible : Visibility.Collapsed;
        if (_web != null) _web.Visibility = mode == Mode.Markdown ? Visibility.Visible : Visibility.Collapsed;
        HexPanel.Visibility = mode == Mode.Hex ? Visibility.Visible : Visibility.Collapsed;
        ImagePanel.Visibility = mode == Mode.Image ? Visibility.Visible : Visibility.Collapsed;
        MenuText.IsChecked = mode == Mode.Text;
        MenuMarkdown.IsChecked = mode == Mode.Markdown;
        MenuHex.IsChecked = mode == Mode.Hex;
        MenuImage.IsChecked = mode == Mode.Image;
        RefreshHighlightsLater();

        if (mode == Mode.Text && decode)
        {
            if (_bytes.Length == 0 && _length > 0) ReloadBytes();
            DecodeText();
            TextView.Focus();
        }
        else if (mode == Mode.Markdown)
        {
            if (_bytes.Length == 0 && _length > 0) ReloadBytes();
            DecodeText();
            ShowMarkdown();
        }
        else if (mode == Mode.Hex)
        {
            if (!_hexOpen)
            {
                try { HexViewer.Open(_path); _hexOpen = true; }
                catch (Exception ex) { StatusText.Text = ex.Message; }
            }
            HexViewer.Focus();
        }
        UpdateStatus();
    }

    private void ReloadBytes()
    {
        try
        {
            using var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int count = (int)Math.Min(_length, MaxTextBytes);
            _bytes = new byte[count];
            fs.ReadAtLeast(_bytes, count, throwOnEndOfStream: false);
            _truncated = _length > MaxTextBytes;
        }
        catch { _bytes = []; }
    }

    // ------------------------------------------------------------------ Markdown

    private async void ShowMarkdown()
    {
        var path = _path;
        var html = MarkdownPage.Build(TextView.Text, Path.GetFileName(path));
        try
        {
            var web = await EnsureWebAsync();
            if (_path != path || _mode != Mode.Markdown) return;   // moved on while WebView2 started
            web.Visibility = Visibility.Visible;
            // Relative images and links resolve against the file's own folder
            web.CoreWebView2.SetVirtualHostNameToFolderMapping(MarkdownPage.DocHost, Path.GetDirectoryName(path)!,
                CoreWebView2HostResourceAccessKind.Allow);
            web.NavigateToString(html);
            web.Focus();
        }
        catch (Exception ex)
        {
            // No WebView2 runtime, or the page is too large for it: show the text instead
            _isMarkdown = false;
            MenuMarkdown.IsEnabled = false;
            SetMode(Mode.Text);
            StatusText.Text += "     Markdown view unavailable: " + ex.Message;
        }
    }

    private Task<WebView2> EnsureWebAsync() => _webReady ??= CreateWebAsync();

    private async Task<WebView2> CreateWebAsync()
    {
        var web = new WebView2 { Visibility = Visibility.Collapsed };
        ContentGrid.Children.Add(web);
        var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KreatonCommander", "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(null, dataFolder);
        await web.EnsureCoreWebView2Async(env);
        var core = web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.NavigationStarting += Web_NavigationStarting;
        core.NewWindowRequested += (_, e) => { e.Handled = true; OpenLink(e.Uri); };
        core.WebMessageReceived += Web_MessageReceived;
        _web = web;
        return web;
    }

    // The page itself is loaded with NavigateToString; any other navigation is a clicked link
    private void Web_NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || e.Uri == "about:blank") return;
        e.Cancel = true;
        OpenLink(e.Uri);
    }

    /// <summary>Links to files next to the document open in the viewer (or their program); web links in the browser.</summary>
    private void OpenLink(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return;
        if (u.Host.Equals(MarkdownPage.DocHost, StringComparison.OrdinalIgnoreCase))
        {
            var dir = Path.GetDirectoryName(_path)!;
            var local = Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(u.AbsolutePath.TrimStart('/'))));
            if (File.Exists(local)) LoadFile(local);
            else if (Directory.Exists(local)) ShellOpen(local);
            else StatusText.Text = $"Not found: {local}";
            return;
        }
        if (u.Scheme is "http" or "https" or "mailto") ShellOpen(uri);
    }

    private void ShellOpen(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = ex.Message; }
    }

    private void Web_MessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        switch (e.TryGetWebMessageAsString())
        {
            case "escape": Close(); break;
            case "1": SetMode(Mode.Text); break;
            case "3": SetMode(Mode.Hex); break;
            case "4": SetMode(Mode.Image); break;
            case "n": Step(1); break;
            case "p": Step(-1); break;
            case "f3": FindNext(); break;
            case "ctrl+f": ShowFind(); break;
            case "ctrl++" or "ctrl+=": ChangeFont(1); break;
            case "ctrl+-": ChangeFont(-1); break;
        }
    }

    // ------------------------------------------------------------------ encoding

    private void DecodeText()
    {
        var (enc, skip) = _encodingKey switch
        {
            "utf8" => (Encoding.UTF8, HasPrefix(_bytes, 0xEF, 0xBB, 0xBF) ? 3 : 0),
            "ansi" => (Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage), 0),
            "oem" => (Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage), 0),
            "utf16" => (Encoding.Unicode, HasPrefix(_bytes, 0xFF, 0xFE) ? 2 : 0),
            _ => Detect(_bytes)
        };
        _encodingName = enc.EncodingName;
        TextView.Text = enc.GetString(_bytes, skip, _bytes.Length - skip);
        TextView.ScrollToHome();
        UpdateHighlights();
    }

    private static (Encoding, int) Detect(byte[] b)
    {
        if (HasPrefix(b, 0xEF, 0xBB, 0xBF)) return (Encoding.UTF8, 3);
        if (HasPrefix(b, 0xFF, 0xFE)) return (Encoding.Unicode, 2);
        if (HasPrefix(b, 0xFE, 0xFF)) return (Encoding.BigEndianUnicode, 2);
        try
        {
            // Strict UTF-8 check (ignore the last bytes - the buffer may cut a character in half).
            new UTF8Encoding(false, true).GetCharCount(b, 0, Math.Max(0, b.Length - 4));
            return (Encoding.UTF8, 0);
        }
        catch (DecoderFallbackException)
        {
            return (Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage), 0);
        }
    }

    private static bool HasPrefix(byte[] b, params byte[] prefix) =>
        b.Length >= prefix.Length && b.AsSpan(0, prefix.Length).SequenceEqual(prefix);

    private void Encoding_Click(object sender, RoutedEventArgs e)
    {
        _encodingKey = (string)((MenuItem)sender).Tag;
        CheckEncodingMenu();
        SetMode(Mode.Text);
    }

    private void CheckEncodingMenu()
    {
        foreach (var item in EncodingMenu.Items.OfType<MenuItem>())
            item.IsChecked = (string)item.Tag == _encodingKey;
    }

    private void UpdateStatus()
    {
        var parts = new List<string> { Path.GetFileName(_path), $"{Fmt.Size(_length)} bytes", _mode.ToString() };
        if (_mode == Mode.Text)
        {
            parts.Add(_encodingName);
            if (_truncated) parts.Add($"showing first {Fmt.Human(MaxTextBytes)} - press 3 for hex view of the whole file");
        }
        if (_mode == Mode.Image) parts.Add(_imageInfo);
        StatusText.Text = string.Join("     ", parts);
    }

    // ------------------------------------------------------------------ find

    private void ShowFind()
    {
        FindBar.Visibility = Visibility.Visible;
        FindBox.Focus();
        FindBox.SelectAll();
        UpdateHighlights();
    }

    private StringComparison FindComparison =>
        FindCase.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Marks every match of the find term in the text view while the find bar is open.</summary>
    private void UpdateHighlights()
    {
        if (_highlighter == null) return;
        if (FindBar.Visibility == Visibility.Visible)
            _highlighter.Search(FindBox.Text, FindComparison);
        else
            _highlighter.Clear();
    }

    private void RefreshHighlightsLater() =>
        Dispatcher.InvokeAsync(() => _highlighter?.Refresh(), DispatcherPriority.Loaded);

    private string MatchCountText()
    {
        if (_highlighter == null || _highlighter.Count == 0) return "";
        var total = _highlighter.Capped ? $"{_highlighter.Count:N0}+" : $"{_highlighter.Count:N0}";
        int n = _highlighter.CurrentOrdinal;
        return n > 0 ? $"match {n:N0} of {total}" : $"{total} {(_highlighter.Count == 1 ? "match" : "matches")}";
    }

    private void FindNext()
    {
        if (string.IsNullOrEmpty(FindBox.Text)) { ShowFind(); return; }
        if (_mode != Mode.Text) SetMode(Mode.Text);

        var term = FindBox.Text;
        var cmp = FindComparison;
        var text = TextView.Text;
        int start = Math.Min(text.Length, TextView.SelectionStart + TextView.SelectionLength);
        int idx = text.IndexOf(term, start, cmp);
        bool wrapped = false;
        if (idx < 0 && start > 0)
        {
            idx = text.IndexOf(term, 0, cmp);
            wrapped = idx >= 0;
        }
        if (idx < 0)
        {
            StatusText.Text = $"\"{term}\" not found";
            return;
        }
        TextView.Select(idx, term.Length);
        int line = TextView.GetLineIndexFromCharacterIndex(idx);
        if (line >= 0) TextView.ScrollToLine(line);
        _highlighter?.SetCurrent(idx);
        UpdateStatus();
        var count = MatchCountText();
        if (count != "") StatusText.Text += "     " + count;
        if (wrapped) StatusText.Text += "     (search wrapped to top)";
    }

    private void FindBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { FindNext(); e.Handled = true; }
    }

    private void FindBox_TextChanged(object sender, TextChangedEventArgs e) => FindTermChanged();
    private void FindCase_Click(object sender, RoutedEventArgs e) => FindTermChanged();

    private void FindTermChanged()
    {
        if (_mode != Mode.Text) return;
        UpdateHighlights();
        UpdateStatus();
        if (FindBox.Text.Length == 0) return;
        var count = MatchCountText();
        StatusText.Text += "     " + (count != "" ? count : $"\"{FindBox.Text}\" not found");
    }

    private void HideFind()
    {
        FindBar.Visibility = Visibility.Collapsed;
        _highlighter?.Clear();
        UpdateStatus();
        FocusContent();
    }

    // ------------------------------------------------------------------ next / previous file

    private void Step(int delta)
    {
        var dir = Path.GetDirectoryName(_path);
        if (dir == null) return;
        try
        {
            var files = Directory.GetFiles(dir);
            Array.Sort(files, (a, b) => Native.StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));
            int i = Array.FindIndex(files, f => string.Equals(f, _path, StringComparison.OrdinalIgnoreCase));
            int next = i + delta;
            if (i >= 0 && next >= 0 && next < files.Length) LoadFile(files[next]);
        }
        catch (Exception ex) { StatusText.Text = ex.Message; }
    }

    // ------------------------------------------------------------------ input

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (FindBox.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Escape) { HideFind(); e.Handled = true; }
            else if (e.Key == Key.F3) { FindNext(); e.Handled = true; }
            return;
        }

        bool handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.F3: FindNext(); break;
            case Key.F when mods == ModifierKeys.Control: ShowFind(); break;
            case Key.D1 or Key.NumPad1 when mods == ModifierKeys.None: SetMode(Mode.Text); break;
            case Key.D2 or Key.NumPad2 when mods == ModifierKeys.None: SetMode(Mode.Markdown); break;
            case Key.D3 or Key.NumPad3 when mods == ModifierKeys.None: SetMode(Mode.Hex); break;
            case Key.D4 or Key.NumPad4 when mods == ModifierKeys.None: SetMode(Mode.Image); break;
            case Key.W when mods == ModifierKeys.None: ToggleWrap(); break;
            case Key.N when mods == ModifierKeys.None: Step(1); break;
            case Key.P when mods == ModifierKeys.None: Step(-1); break;
            case Key.OemPlus or Key.Add when mods == ModifierKeys.Control: ChangeFont(1); break;
            case Key.OemMinus or Key.Subtract when mods == ModifierKeys.Control: ChangeFont(-1); break;
            default: handled = false; break;
        }
        e.Handled = handled;
    }

    private void FocusContent()
    {
        if (_mode == Mode.Hex) HexViewer.Focus();
        else if (_mode == Mode.Markdown && _web != null) _web.Focus();
        else TextView.Focus();
    }

    private void ToggleWrap()
    {
        bool wrap = TextView.TextWrapping != TextWrapping.Wrap;
        TextView.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        TextView.HorizontalScrollBarVisibility = wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        MenuWrap.IsChecked = wrap;
        RefreshHighlightsLater();
    }

    private void ChangeFont(int delta)
    {
        TextView.FontSize = Math.Clamp(TextView.FontSize + delta, 7, 40);
        HexViewer.FontSize = TextView.FontSize;
        HexViewer.Redraw();
        RefreshHighlightsLater();
        if (_web != null) _web.ZoomFactor = TextView.FontSize / 13.0;
    }

    private void ModeText_Click(object sender, RoutedEventArgs e) => SetMode(Mode.Text);
    private void ModeMarkdown_Click(object sender, RoutedEventArgs e) => SetMode(Mode.Markdown);
    private void ModeHex_Click(object sender, RoutedEventArgs e) => SetMode(Mode.Hex);
    private void ModeImage_Click(object sender, RoutedEventArgs e) => SetMode(Mode.Image);
    private void Wrap_Click(object sender, RoutedEventArgs e) { ToggleWrap(); MenuWrap.IsChecked = TextView.TextWrapping == TextWrapping.Wrap; }
    private void FontUp_Click(object sender, RoutedEventArgs e) => ChangeFont(1);
    private void FontDown_Click(object sender, RoutedEventArgs e) => ChangeFont(-1);
    private void Find_Click(object sender, RoutedEventArgs e) => ShowFind();
    private void FindNext_Click(object sender, RoutedEventArgs e) => FindNext();
    private void CloseFind_Click(object sender, RoutedEventArgs e) => HideFind();
    private void Next_Click(object sender, RoutedEventArgs e) => Step(1);
    private void Prev_Click(object sender, RoutedEventArgs e) => Step(-1);
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Window_Closed(object? sender, EventArgs e)
    {
        HexViewer.Close();
        _web?.Dispose();
    }
}
