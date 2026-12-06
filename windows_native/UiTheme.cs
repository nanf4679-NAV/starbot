using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace StarBot;

public static class UiTheme
{
    // Deep Mysterious Starry Sky Surfaces (ZERO GREEN)
    public static readonly Brush PineRail = MakeLinear("#060813", "#0B1024", 90);
    public static readonly SolidColorBrush PineActive = BrushHex("#1C254A");
    public static readonly Brush LinenSidebar = MakeLinear("#0C1226", "#101833", 90);
    public static readonly Brush WarmPaper = MakeLinear("#080C1B", "#0E1530", 115);

    public static readonly SolidColorBrush CardWhite = BrushHex("#151E3D");
    public static readonly SolidColorBrush CardSoft = BrushHex("#101731");
    public static readonly SolidColorBrush CardHover = BrushHex("#1D2852");
    public static readonly SolidColorBrush InputBg = BrushHex("#0D1329");

    public static readonly SolidColorBrush LineBorder = BrushHex("#243163");
    public static readonly SolidColorBrush LineStrong = BrushHex("#354687");

    // Starlight Typography
    public static readonly SolidColorBrush InkPrimary = BrushHex("#EEF2FF");
    public static readonly SolidColorBrush InkSecondary = BrushHex("#9CA9D1");
    public static readonly SolidColorBrush InkMuted = BrushHex("#67759E");

    // Nebula Violet-Indigo Primary (Replaces old Spruce Green completely!)
    public static readonly SolidColorBrush Spruce = BrushHex("#6C5CE7");
    public static readonly Brush NebulaGradient = MakeLinear("#5B4CF5", "#865DFF", 25);
    public static readonly SolidColorBrush SpruceHover = BrushHex("#7E6FF2");
    public static readonly SolidColorBrush SpruceSoft = BrushHex("#211E4A");

    // Supernova Rose-Gold Delegation Accent
    public static readonly SolidColorBrush Terracotta = BrushHex("#C084FC");
    public static readonly SolidColorBrush TerracottaSoft = BrushHex("#241B42");

    // Celestial Ice-Blue Voice / Companion Accent
    public static readonly SolidColorBrush Lagoon = BrushHex("#38BDF8");
    public static readonly SolidColorBrush LagoonSoft = BrushHex("#13274A");

    // Starlight Gold Waiting State
    public static readonly SolidColorBrush AmberText = BrushHex("#FCD34D");
    public static readonly SolidColorBrush AmberSoft = BrushHex("#261F14");
    public static readonly SolidColorBrush AmberBorder = BrushHex("#8A6A28");

    // Crimson Flare Error / Hangup
    public static readonly SolidColorBrush DangerText = BrushHex("#FDA4AF");
    public static readonly SolidColorBrush DangerSoft = BrushHex("#331626");

    public static readonly FontFamily BodyFont = new("Microsoft YaHei UI, Segoe UI");
    public static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas, Microsoft YaHei UI");

    public static SolidColorBrush BrushHex(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    public static LinearGradientBrush MakeLinear(string startHex, string endHex, double angleDeg)
    {
        var start = (Color)ColorConverter.ConvertFromString(startHex);
        var end = (Color)ColorConverter.ConvertFromString(endHex);
        var b = new LinearGradientBrush(start, end, angleDeg);
        b.Freeze();
        return b;
    }

    public static TextBox CreateInput(string placeholder, bool multiline = false)
    {
        var tb = new TextBox
        {
            FontFamily = BodyFont,
            FontSize = 12.2,
            Foreground = InkPrimary,
            CaretBrush = Lagoon,
            Background = BrushHex("#0D142D"),
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 6, 9, 6),
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
            Tag = placeholder,
        };
        var tpl = new ControlTemplate(typeof(TextBox));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "bd";
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        var grid = new FrameworkElementFactory(typeof(Grid));
        var ph = new FrameworkElementFactory(typeof(TextBlock));
        ph.Name = "ph";
        ph.SetValue(TextBlock.TextProperty, new TemplateBindingExtension(FrameworkElement.TagProperty));
        ph.SetValue(TextBlock.ForegroundProperty, InkMuted);
        ph.SetValue(TextBlock.FontSizeProperty, 11.8);
        ph.SetValue(FrameworkElement.MarginProperty, new Thickness(11, 6, 9, 6));
        ph.SetValue(UIElement.IsHitTestVisibleProperty, false);
        ph.SetValue(FrameworkElement.VerticalAlignmentProperty, multiline ? VerticalAlignment.Top : VerticalAlignment.Center);
        ph.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        ph.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
        var host = new FrameworkElementFactory(typeof(ScrollViewer));
        host.Name = "PART_ContentHost";
        host.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 2, 0));
        grid.AppendChild(ph);
        grid.AppendChild(host);
        bd.AppendChild(grid);
        tpl.VisualTree = bd;

        var emptyTrig = new Trigger { Property = TextBox.TextProperty, Value = "" };
        emptyTrig.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "ph"));
        tpl.Triggers.Add(emptyTrig);
        var focusTrig = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focusTrig.Setters.Add(new Setter(Border.BorderBrushProperty, BrushHex("#7C5CFF"), "bd"));
        tpl.Triggers.Add(focusTrig);
        tb.Template = tpl;
        return tb;
    }

    public static Button CreatePillButton(string text, bool primary = false, bool lagoon = false, bool quiet = false, bool danger = false)
    {
        Brush bg = primary ? NebulaGradient : danger ? DangerSoft : lagoon ? LagoonSoft : quiet ? Brushes.Transparent : CardWhite;
        Brush fg = primary ? Brushes.White : danger ? DangerText : lagoon ? Lagoon : InkPrimary;
        Brush border = primary ? BrushHex("#8E7BFF") : danger ? BrushHex("#802C49") : lagoon ? BrushHex("#284D8A") : quiet ? Brushes.Transparent : LineBorder;

        var btn = new Button
        {
            Content = text,
            FontFamily = BodyFont,
            FontSize = 12.5,
            FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = fg,
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(13, 6, 13, 6),
            Cursor = System.Windows.Input.Cursors.Hand,
        };

        var template = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "bd";
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        template.VisualTree = bd;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty,
            primary ? MakeLinear("#6D5FF8", "#9772FF", 25) : danger ? BrushHex("#47172C") : lagoon ? BrushHex("#1B3563") : CardHover, "bd"));
        hover.Setters.Add(new Setter(Border.BorderBrushProperty,
            primary ? BrushHex("#B4A6FF") : danger ? DangerText : LineStrong, "bd"));
        template.Triggers.Add(hover);

        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42, "bd"));
        template.Triggers.Add(disabled);

        btn.Template = template;
        btn.UseLayoutRounding = true;
        btn.SnapsToDevicePixels = true;
        var pressShift = new TranslateTransform(0, 0);
        btn.RenderTransform = pressShift;
        btn.PreviewMouseLeftButtonDown += (_, _) => pressShift.Y = 1;
        btn.PreviewMouseLeftButtonUp += (_, _) => pressShift.Y = 0;
        btn.MouseLeave += (_, _) => pressShift.Y = 0;
        return btn;
    }

    /// <summary>
    /// 统一矢量图标库（取代模糊/单色线条的 Windows 系统 Emoji，保持高分屏锐利与配色一致）。
    /// </summary>
    public static FrameworkElement CreateVectorIcon(string iconKey, Brush brush, double size = 13.5)
    {
        (string geo, bool filled) = iconKey switch
        {
            "phone" => ("M3.2,2.5 C2.7,2.5 2.3,2.9 2.3,3.5 C2.3,9.1 6.9,13.7 12.5,13.7 C13.1,13.7 13.5,13.3 13.5,12.8 L13.5,10.6 C13.5,10.1 13.1,9.7 12.6,9.7 L10.3,9.7 C9.9,9.7 9.6,9.9 9.4,10.2 L8.7,11.1 C7.1,10.3 5.7,8.9 4.9,7.3 L5.8,6.6 C6.1,6.4 6.3,6.1 6.3,5.7 L6.3,3.4 C6.3,2.9 5.9,2.5 5.4,2.5 Z", false),
            "mic" => ("M8,1.8 A2.3,2.3 0 0 1 10.3,4.1 L10.3,7.7 A2.3,2.3 0 0 1 5.7,7.7 L5.7,4.1 A2.3,2.3 0 0 1 8,1.8 Z M3.5,7.4 A4.5,4.5 0 0 0 12.5,7.4 M8,11.9 L8,14.2 M5.6,14.2 L10.4,14.2", false),
            "planet" => ("M8,4.2 A3.8,3.8 0 1 0 8,11.8 A3.8,3.8 0 1 0 8,4.2 Z M1.6,9.2 C4.2,11.1 11.8,7.1 14.4,6.4", false),
            "layers" => ("M8,2.2 L14,5.5 L8,8.8 L2,5.5 Z M2,8.5 L8,11.8 L14,8.5 M2,11.3 L8,14.3 L14,11.3", false),
            "team" => ("M5.5,7.2 A2.3,2.3 0 1 0 5.5,2.6 A2.3,2.3 0 1 0 5.5,7.2 Z M1.8,13.4 C1.8,10.9 3.4,9.6 5.5,9.6 C7.6,9.6 9.2,10.9 9.2,13.4 M11,7.5 A1.9,1.9 0 1 0 11,3.7 M10.2,9.8 C12.2,9.9 13.8,11 14,13.4", false),
            "paperclip" => ("M12.4,6.7 L6.7,12.4 A2.6,2.6 0 0 1 3.0,8.7 L9.3,2.4 A1.8,1.8 0 0 1 11.8,4.9 L5.7,11.0 A1.0,1.0 0 0 1 4.3,9.6 L9.6,4.3", false),
            "globe" => ("M8,1.8 A6.2,6.2 0 1 0 8,14.2 A6.2,6.2 0 1 0 8,1.8 Z M2,8 L14,8 M8,1.8 C9.9,3.8 9.9,12.2 8,14.2 M8,1.8 C6.1,3.8 6.1,12.2 8,14.2", false),
            "monitor" => ("M2,3.2 A1.2,1.2 0 0 1 3.2,2 L12.8,2 A1.2,1.2 0 0 1 14,3.2 L14,10 A1.2,1.2 0 0 1 12.8,11.2 L3.2,11.2 A1.2,1.2 0 0 1 2,10 Z M5.4,14 L10.6,14 M8,11.2 L8,14", false),
            "sparkles" => ("M8,1.2 L9.5,6.2 L14.5,7.7 L9.5,9.2 L8,14.2 L6.5,9.2 L1.5,7.7 L6.5,6.2 Z", true),
            "shield" => ("M8,1.8 L13.2,4.0 L13.2,7.9 C13.2,11.2 10.9,13.5 8,14.5 C5.1,13.5 2.8,11.2 2.8,7.9 L2.8,4.0 Z", false),
            "cpu" => ("M4.8,4.8 L11.2,4.8 L11.2,11.2 L4.8,11.2 Z M6.5,1.8 L6.5,4.8 M9.5,1.8 L9.5,4.8 M6.5,11.2 L6.5,14.2 M9.5,11.2 L9.5,14.2 M1.8,6.5 L4.8,6.5 M1.8,9.5 L4.8,9.5 M11.2,6.5 L14.2,6.5 M11.2,9.5 L14.2,9.5", false),
            "copy" => ("M5.5,5.5 L12.5,5.5 A1,1 0 0 1 13.5,6.5 L13.5,13 A1,1 0 0 1 12.5,14 L5.5,14 A1,1 0 0 1 4.5,13 L4.5,6.5 A1,1 0 0 1 5.5,5.5 Z M3,10.5 L2.5,10.5 A1,1 0 0 1 1.5,9.5 L1.5,3 A1,1 0 0 1 2.5,2 L9.5,2 A1,1 0 0 1 10.5,3 L10.5,3.5", false),
            "edit" => ("M11.3,2.3 L13.7,4.7 L5.2,13.2 L2.2,13.8 L2.8,10.8 Z M9.4,4.2 L11.8,6.6", false),
            "refresh" => ("M13.3,7.7 A5.3,5.3 0 1 1 11.7,4.1 M12.2,1.9 L12.2,4.8 L9.3,4.8", false),
            "stop" => ("M4,4 L12,4 L12,12 L4,12 Z", true),
            "send" => ("M8,13 L8,3 M4.2,6.8 L8,3 L11.8,6.8", false),
            "queue" => ("M2.5,4.2 L10.5,4.2 M2.5,8 L8.5,8 M2.5,11.8 L7.5,11.8 M11.8,8.4 L11.8,13.6 M9.5,11.2 L11.8,13.6 L14.1,11.2", false),
            "info" => ("M8,1.8 A6.2,6.2 0 1 0 8,14.2 A6.2,6.2 0 1 0 8,1.8 Z M8,7.1 L8,11.2 M8,4.7 L8,5.1", false),
            "check" => ("M3,8.3 L6.4,11.7 L13.2,4.5", false),
            "alert" => ("M8,2.2 L14.2,13.2 L1.8,13.2 Z M8,6.3 L8,9.4 M8,11.2 L8,11.6", false),
            "plus" => ("M8,3 L8,13 M3,8 L13,8", false),
            "trash" => ("M3,4.5 L13,4.5 M5.5,4.5 L5.5,3 A0.8,0.8 0 0 1 6.3,2.2 L9.7,2.2 A0.8,0.8 0 0 1 10.5,3 L10.5,4.5 M4.3,4.5 L5,13.2 A1,1 0 0 0 6,14 L10,14 A1,1 0 0 0 11,13.2 L11.7,4.5", false),
            "broom" => ("M2.5,13.5 L6.5,9.5 M5.4,8.4 L11.8,2 L14,4.2 L7.6,10.6 Z M3.2,10.8 L5.2,12.8", false),
            _ => ("M8,2 L9.6,6.4 L14,8 L9.6,9.6 L8,14 L6.4,9.6 L2,8 L6.4,6.4 Z", true),
        };

        var p = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(geo),
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            SnapsToDevicePixels = false,
        };
        if (filled)
        {
            p.Fill = brush;
        }
        else
        {
            p.Stroke = brush;
            p.StrokeThickness = 1.5;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
        }
        return p;
    }

    public static StackPanel CreateIconText(string iconKey, string text, Brush? iconBrush = null, Brush? textBrush = null, double iconSize = 13, double fontSize = 12.2, FontWeight? weight = null)
    {
        var fg = textBrush ?? InkPrimary;
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var ico = CreateVectorIcon(iconKey, iconBrush ?? fg, iconSize);
        ico.Margin = new Thickness(0, 0, 5.5, 0);
        sp.Children.Add(ico);
        sp.Children.Add(new TextBlock
        {
            Text = text,
            FontFamily = BodyFont,
            FontSize = fontSize,
            FontWeight = weight ?? FontWeights.Normal,
            Foreground = fg,
            VerticalAlignment = VerticalAlignment.Center,
        });
        return sp;
    }

    public static Border CreateBadge(string text, Brush bg, Brush fg, Brush? border = null)
    {
        return new Border
        {
            Background = bg,
            BorderBrush = border ?? bg,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontFamily = BodyFont,
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = fg,
            }
        };
    }

    public static TextBox CreateInputBox(string placeholder = "", bool multiline = false)
    {
        var tb = new TextBox
        {
            FontFamily = BodyFont,
            FontSize = 13,
            Foreground = InkPrimary,
            CaretBrush = Lagoon,
            Background = InputBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Tag = placeholder,
        };
        const string roundedTbXaml = """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="TextBox">
              <Border x:Name="bd"
                      Background="{TemplateBinding Background}"
                      BorderBrush="{TemplateBinding BorderBrush}"
                      BorderThickness="{TemplateBinding BorderThickness}"
                      CornerRadius="10">
                <ScrollViewer x:Name="PART_ContentHost" Margin="2,0,2,0" VerticalAlignment="Top"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsKeyboardFocusWithin" Value="True">
                  <Setter TargetName="bd" Property="BorderBrush" Value="#6C5CE7"/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """;
        tb.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(roundedTbXaml);
        return tb;
    }

    private static readonly Regex InlineMarkdownRegex = new(@"(`[^`\r\n]+`|\*\*[^*\r\n]+\*\*)", RegexOptions.Compiled);
    private static readonly Regex NumberedListRegex = new(@"^(\d+[\.\、])\s+(.*)$", RegexOptions.Compiled);

    /// <summary>
    /// Pure native WPF rich Markdown block renderer (headings, bold, inline code, fenced code blocks, lists, blockquotes).
    /// </summary>
    public static FrameworkElement CreateMarkdownElement(string? markdown, Brush defaultFg, double fontSize = 13.5)
    {
        string src = (markdown ?? "").Replace("\r\n", "\n").TrimEnd();
        if (string.IsNullOrEmpty(src))
        {
            return new TextBlock { Text = "", FontSize = fontSize, Foreground = defaultFg };
        }

        var root = new StackPanel();
        var lines = src.Split('\n');
        bool inCodeFence = false;
        string codeLang = "";
        var codeBuf = new List<string>();
        var paraBuf = new List<string>();

        void FlushParagraph()
        {
            if (paraBuf.Count == 0) return;
            string joined = string.Join("\n", paraBuf);
            paraBuf.Clear();
            var tb = BuildInlineTextBlock(joined, defaultFg, fontSize);
            tb.Margin = new Thickness(0, 0, 0, 6);
            root.Children.Add(tb);
        }

        void FlushCodeFence()
        {
            string code = string.Join("\n", codeBuf);
            string langLabel = string.IsNullOrWhiteSpace(codeLang) ? "代码" : codeLang.Trim().ToUpperInvariant();
            codeBuf.Clear();
            codeLang = "";

            var codeStack = new StackPanel();
            var headerDock = new DockPanel
            {
                Background = BrushHex("#101733"),
                LastChildFill = false,
            };
            var headerBar = new Border
            {
                Background = BrushHex("#101733"),
                BorderBrush = BrushHex("#24315F"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(9, 9, 0, 0),
                Padding = new Thickness(12, 5, 8, 5),
                Child = headerDock,
            };
            headerDock.Children.Add(new TextBlock
            {
                Text = langLabel,
                FontFamily = MonoFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = InkMuted,
                VerticalAlignment = VerticalAlignment.Center,
            });
            var copyText = new TextBlock
            {
                Text = "📋 复制代码",
                FontSize = 11,
                Foreground = InkSecondary,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var copyCodeBtn = new Border
            {
                Background = BrushHex("#18224A"),
                BorderBrush = BrushHex("#2F3F7A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 2, 8, 2),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = copyText,
            };
            copyCodeBtn.MouseEnter += (_, _) => copyCodeBtn.Background = BrushHex("#233268");
            copyCodeBtn.MouseLeave += (_, _) => copyCodeBtn.Background = BrushHex("#18224A");
            copyCodeBtn.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                try { Clipboard.SetText(code); } catch { }
                copyText.Text = "✓ 已复制";
                copyText.Foreground = Lagoon;
                var resetTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                resetTimer.Tick += (_, _) =>
                {
                    resetTimer.Stop();
                    copyText.Text = "📋 复制代码";
                    copyText.Foreground = InkSecondary;
                };
                resetTimer.Start();
            };
            DockPanel.SetDock(copyCodeBtn, Dock.Right);
            headerDock.Children.Add(copyCodeBtn);
            codeStack.Children.Add(headerBar);

            codeStack.Children.Add(new TextBox
            {
                Text = code,
                IsReadOnly = true,
                FontFamily = MonoFont,
                FontSize = Math.Max(11.5, fontSize - 1.2),
                Foreground = BrushHex("#D8E4FF"),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(12, 9, 12, 10),
                TextWrapping = TextWrapping.Wrap,
            });

            var codeBorder = new Border
            {
                Background = BrushHex("#0A0F22"),
                BorderBrush = BrushHex("#28366B"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 3, 0, 8),
                Child = codeStack,
            };
            root.Children.Add(codeBorder);
        }

        foreach (string rawLine in lines)
        {
            string trimmed = rawLine.TrimStart();
            if (trimmed.StartsWith("```"))
            {
                FlushParagraph();
                if (inCodeFence)
                {
                    FlushCodeFence();
                    inCodeFence = false;
                }
                else
                {
                    inCodeFence = true;
                    codeLang = trimmed.Length > 3 ? trimmed[3..].Trim() : "";
                }
                continue;
            }

            if (inCodeFence)
            {
                codeBuf.Add(rawLine);
                continue;
            }

            if (string.IsNullOrWhiteSpace(rawLine))
            {
                FlushParagraph();
                continue;
            }

            // Headings (#, ##, ###, ####)
            if (trimmed.StartsWith('#'))
            {
                int level = 0;
                while (level < trimmed.Length && trimmed[level] == '#') level++;
                if (level is >= 1 and <= 4 && level < trimmed.Length && trimmed[level] == ' ')
                {
                    FlushParagraph();
                    string hText = trimmed[(level + 1)..].Trim();
                    double hSize = level switch { 1 => fontSize + 3.0, 2 => fontSize + 1.8, 3 => fontSize + 0.8, _ => fontSize + 0.2 };
                    var hTb = BuildInlineTextBlock(hText, InkPrimary, hSize);
                    hTb.FontWeight = FontWeights.Bold;
                    hTb.Margin = new Thickness(0, root.Children.Count == 0 ? 0 : 6, 0, 4);
                    root.Children.Add(hTb);
                    continue;
                }
            }

            // Blockquote (> ...)
            if (trimmed.StartsWith("> ") || trimmed == ">")
            {
                FlushParagraph();
                string qText = trimmed.Length > 2 ? trimmed[2..].Trim() : "";
                var qBorder = new Border
                {
                    BorderBrush = Spruce,
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 2, 4, 2),
                    Margin = new Thickness(0, 2, 0, 6),
                    Child = BuildInlineTextBlock(qText, InkSecondary, fontSize - 0.3),
                };
                root.Children.Add(qBorder);
                continue;
            }

            // Unordered List (- / * / •)
            if (trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("• "))
            {
                FlushParagraph();
                string itemText = trimmed[2..].Trim();
                int indent = Math.Min(28, (rawLine.Length - trimmed.Length) * 6);
                var row = new DockPanel { Margin = new Thickness(indent, 0, 0, 4) };
                var bullet = new TextBlock
                {
                    Text = "•",
                    Foreground = Lagoon,
                    FontWeight = FontWeights.Bold,
                    FontSize = fontSize,
                    Width = 14,
                    VerticalAlignment = VerticalAlignment.Top,
                };
                DockPanel.SetDock(bullet, Dock.Left);
                row.Children.Add(bullet);
                row.Children.Add(BuildInlineTextBlock(itemText, defaultFg, fontSize));
                root.Children.Add(row);
                continue;
            }

            // Ordered List (1. / 2. / 1、)
            var numMatch = NumberedListRegex.Match(trimmed);
            if (numMatch.Success)
            {
                FlushParagraph();
                int indent = Math.Min(28, (rawLine.Length - trimmed.Length) * 6);
                var row = new DockPanel { Margin = new Thickness(indent, 0, 0, 4) };
                var numBlock = new TextBlock
                {
                    Text = numMatch.Groups[1].Value,
                    Foreground = BrushHex("#A5B4FC"),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = fontSize,
                    MinWidth = 20,
                    Margin = new Thickness(0, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                };
                DockPanel.SetDock(numBlock, Dock.Left);
                row.Children.Add(numBlock);
                row.Children.Add(BuildInlineTextBlock(numMatch.Groups[2].Value, defaultFg, fontSize));
                root.Children.Add(row);
                continue;
            }

            paraBuf.Add(rawLine);
        }

        if (inCodeFence && codeBuf.Count > 0) FlushCodeFence();
        FlushParagraph();

        if (root.Children.Count == 1 && root.Children[0] is FrameworkElement single)
        {
            // 必须先从临时容器 root 解除逻辑父子关系，否则加入消息卡片时会触发 WPF InvalidOperationException 闪退！
            root.Children.Clear();
            single.Margin = new Thickness(0);
            return single;
        }
        if (root.Children.Count > 0 && root.Children[^1] is FrameworkElement last)
        {
            last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);
        }
        return root;
    }

    private static TextBlock BuildInlineTextBlock(string text, Brush fg, double fontSize)
    {
        var tb = new TextBlock
        {
            FontFamily = BodyFont,
            FontSize = fontSize,
            Foreground = fg,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = Math.Round(fontSize * 1.55),
        };
        int pos = 0;
        foreach (Match m in InlineMarkdownRegex.Matches(text))
        {
            if (m.Index > pos)
            {
                tb.Inlines.Add(new Run(text[pos..m.Index]));
            }
            string tok = m.Value;
            if (tok.StartsWith("**") && tok.EndsWith("**") && tok.Length > 4)
            {
                tb.Inlines.Add(new Run(tok[2..^2])
                {
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                });
            }
            else if (tok.StartsWith('`') && tok.EndsWith('`') && tok.Length > 2)
            {
                tb.Inlines.Add(new Run(" " + tok[1..^1] + " ")
                {
                    FontFamily = MonoFont,
                    FontSize = Math.Max(11.5, fontSize - 1.0),
                    Foreground = BrushHex("#7DD3FC"),
                    Background = BrushHex("#132046"),
                });
            }
            else
            {
                tb.Inlines.Add(new Run(tok));
            }
            pos = m.Index + m.Length;
        }
        if (pos < text.Length)
        {
            tb.Inlines.Add(new Run(text[pos..]));
        }
        return tb;
    }
}

/// <summary>
/// Hardware-accelerated WPF animation helpers for silky-smooth UI transitions.
/// </summary>
public static class UiMotion
{
    private static readonly CubicEase OutCubic = new() { EasingMode = EasingMode.EaseOut };
    private static readonly BackEase OutSpring = new() { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };

    public static void SlideFadeIn(UIElement element, double fromY = 14, double fromX = 0, int durationMs = 240, int delayMs = 0)
    {
        var trans = new TranslateTransform(fromX, fromY);
        element.RenderTransform = trans;
        element.Opacity = 0;

        var dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
        var begin = TimeSpan.FromMilliseconds(delayMs);

        var fade = new DoubleAnimation(0, 1, dur) { BeginTime = begin, EasingFunction = OutCubic };
        element.BeginAnimation(UIElement.OpacityProperty, fade);

        if (Math.Abs(fromY) > 0.01)
        {
            var animY = new DoubleAnimation(fromY, 0, dur) { BeginTime = begin, EasingFunction = OutCubic };
            trans.BeginAnimation(TranslateTransform.YProperty, animY);
        }
        if (Math.Abs(fromX) > 0.01)
        {
            var animX = new DoubleAnimation(fromX, 0, dur) { BeginTime = begin, EasingFunction = OutCubic };
            trans.BeginAnimation(TranslateTransform.XProperty, animX);
        }
    }

    public static void CrossfadeStage(UIElement element)
    {
        SlideFadeIn(element, fromY: 8, fromX: 0, durationMs: 190);
    }

    public static void PopOpen(UIElement element)
    {
        var group = new TransformGroup();
        var scale = new ScaleTransform(0.95, 0.95);
        var trans = new TranslateTransform(0, 8);
        group.Children.Add(scale);
        group.Children.Add(trans);
        element.RenderTransformOrigin = new Point(0.5, 1.0);
        element.RenderTransform = group;
        element.Opacity = 0;

        var dur = new Duration(TimeSpan.FromMilliseconds(210));
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = OutCubic });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, dur) { EasingFunction = OutSpring });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, dur) { EasingFunction = OutSpring });
        trans.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, dur) { EasingFunction = OutCubic });
    }

    public static void AttachSpring(FrameworkElement el, double hoverScale = 1.025, double pressScale = 0.96)
    {
        var scale = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = scale;

        void AnimateTo(double target, int ms, IEasingFunction ease)
        {
            var d = new Duration(TimeSpan.FromMilliseconds(ms));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(target, d) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(target, d) { EasingFunction = ease });
        }

        el.MouseEnter += (_, _) => AnimateTo(hoverScale, 150, OutCubic);
        el.MouseLeave += (_, _) => AnimateTo(1.0, 180, OutCubic);
        el.PreviewMouseLeftButtonDown += (_, _) => AnimateTo(pressScale, 90, OutCubic);
        el.PreviewMouseLeftButtonUp += (_, _) => AnimateTo(el.IsMouseOver ? hoverScale : 1.0, 180, OutSpring);
    }
}

/// <summary>
/// 真 3D 纵深星海透视画布：每颗星辰拥有 (X, Y, Z) 立体坐标，支持鼠标移动 3D 视差景深
/// 以及发送消息时的「星际跃迁微加速」动态反馈（零绿色）。
/// </summary>
public sealed class StarfieldBackdrop : Canvas
{
    private sealed class Star3D
    {
        public required Ellipse Dot;
        public double X; // -1.1 .. 1.1
        public double Y; // -1.1 .. 1.1
        public double Z; // 0.18 .. 1.0 (越小越近)
        public double BaseSize;
        public double BaseOpacity;
        public double Speed;
        public double Phase;
    }

    private readonly List<Star3D> _stars = new();
    private readonly Ellipse _nebulaA;
    private readonly Ellipse _nebulaB;
    private readonly DispatcherTimer _timer;
    private double _time;
    private double _targetPx;
    private double _targetPy;
    private double _px;
    private double _py;
    private double _warpBoost;

    public StarfieldBackdrop(int starCount = 62)
    {
        IsHitTestVisible = false;
        ClipToBounds = true;

        _nebulaA = new Ellipse
        {
            Width = 540,
            Height = 440,
            Fill = new RadialGradientBrush(Color.FromArgb(52, 108, 92, 231), Colors.Transparent),
        };
        SetLeft(_nebulaA, -120);
        SetTop(_nebulaA, -140);
        Children.Add(_nebulaA);

        _nebulaB = new Ellipse
        {
            Width = 500,
            Height = 400,
            Fill = new RadialGradientBrush(Color.FromArgb(40, 56, 189, 248), Colors.Transparent),
        };
        SetLeft(_nebulaB, 380);
        SetTop(_nebulaB, 220);
        Children.Add(_nebulaB);

        var rng = new Random(4207);
        for (int i = 0; i < starCount; i++)
        {
            double baseSize = i % 9 == 0 ? 3.2 : i % 3 == 0 ? 2.2 : 1.5;
            string hex = i % 7 == 0 ? "#A5B4FC" : i % 5 == 0 ? "#7DD3FC" : i % 11 == 0 ? "#E879F9" : "#E0E7FF";
            double baseOp = 0.22 + rng.NextDouble() * 0.48;
            var dot = new Ellipse
            {
                Width = baseSize,
                Height = baseSize,
                Fill = UiTheme.BrushHex(hex),
                Opacity = baseOp,
            };
            Children.Add(dot);
            _stars.Add(new Star3D
            {
                Dot = dot,
                X = (rng.NextDouble() - 0.5) * 2.1,
                Y = (rng.NextDouble() - 0.5) * 2.1,
                Z = 0.22 + rng.NextDouble() * 0.78,
                BaseSize = baseSize,
                BaseOpacity = baseOp,
                Speed = 0.7 + rng.NextDouble() * 1.8,
                Phase = rng.NextDouble() * Math.PI * 2,
            });
        }

        SizeChanged += (_, _) => StepStars();
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(36) };
        _timer.Tick += (_, _) => StepStars();
        Loaded += (_, _) => { StepStars(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    public void SetParallax(double normX, double normY)
    {
        _targetPx = Math.Clamp(normX, -1.0, 1.0);
        _targetPy = Math.Clamp(normY, -1.0, 1.0);
    }

    public void TriggerWarp(double intensity = 1.0)
    {
        _warpBoost = Math.Min(1.6, _warpBoost + intensity);
    }

    private void StepStars()
    {
        double w = Math.Max(ActualWidth, 320);
        double h = Math.Max(ActualHeight, 240);
        double cx = w * 0.5;
        double cy = h * 0.5;

        _time += 0.055;
        _px += (_targetPx - _px) * 0.12;
        _py += (_targetPy - _py) * 0.12;
        _warpBoost *= 0.92;
        if (_warpBoost < 0.005) _warpBoost = 0;

        // 星云缓慢反向 3D 视差漂移
        SetLeft(_nebulaA, -120 - _px * 26);
        SetTop(_nebulaA, -140 - _py * 20);
        SetLeft(_nebulaB, Math.Max(120, w - 360) + _px * 34);
        SetTop(_nebulaB, Math.Max(80, h - 300) + _py * 24);

        double dz = 0.0012 + _warpBoost * 0.014;
        foreach (var s in _stars)
        {
            s.Z -= dz;
            if (s.Z < 0.16)
            {
                s.Z = 1.0;
            }
            double depthFactor = 1.0 / s.Z;
            double sx = cx + (s.X * 0.48 * w) * (0.45 + 0.55 * depthFactor * 0.42) - _px * 30.0 * (1.15 - s.Z);
            double sy = cy + (s.Y * 0.48 * h) * (0.45 + 0.55 * depthFactor * 0.42) - _py * 22.0 * (1.15 - s.Z);

            double sz = Math.Clamp(s.BaseSize * (0.65 + (1.0 - s.Z) * 0.95), 1.1, 4.8);
            s.Dot.Width = sz;
            s.Dot.Height = sz;
            SetLeft(s.Dot, sx);
            SetTop(s.Dot, sy);

            double wave = 0.5 + 0.5 * Math.Sin(_time * s.Speed + s.Phase);
            double proximity = 0.48 + (1.0 - s.Z) * 0.52;
            s.Dot.Opacity = Math.Clamp(s.BaseOpacity * proximity * (0.55 + 0.85 * wave + _warpBoost * 0.35), 0.08, 0.96);
        }
    }
}

/// <summary>
/// Pure WPF GPU-accelerated vector portrait control styled for the Starry Cosmos theme (zero green).
/// </summary>
public sealed class AvatarControl : Border
{
    public AvatarControl(string kind, double size = 36)
    {
        Width = size;
        Height = size;
        CornerRadius = new CornerRadius(size * 0.30);
        BorderBrush = UiTheme.BrushHex("#344482");
        BorderThickness = new Thickness(1);
        ClipToBounds = true;

        string normalized = NormalizeKind(kind);
        if (normalized.StartsWith("emoji:", StringComparison.Ordinal))
        {
            string glyph = normalized[6..];
            Background = new LinearGradientBrush(
                Color.FromRgb(30, 36, 82),
                Color.FromRgb(49, 34, 92),
                45);
            Child = new TextBlock
            {
                Text = glyph,
                FontSize = Math.Max(14, size * 0.54),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.White,
            };
            return;
        }
        var canvas = new Canvas { Width = 40, Height = 40 };
        var vb = new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = canvas
        };
        Child = vb;
        RenderCharacter(canvas, normalized);
    }

    private static string NormalizeKind(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "lead";
        string raw = id.Trim();
        string key = raw.ToLowerInvariant();
        if (key.StartsWith("role:")) key = key[5..];
        if (key.StartsWith("group:")) return "group";
        return key switch
        {
            "lead" or "fox" or "🦊" => "lead",
            "pal" or "voice" or "🐬" => "pal",
            "research" or "owl" or "🦉" => "research",
            "builder" or "bear" or "🐻" => "builder",
            "verifier" or "panda" or "🐼" => "verifier",
            "planner" or "penguin" or "🐧" => "planner",
            "writer" or "cat" or "🐱" => "writer",
            "companion" or "bunny" or "🐰" => "companion",
            "spark" or "muse" or "companion2" or "dog" or "🐶" => "spark",
            "code_forge" or "lion" or "🦁" => "lion",
            "data_hawk" or "tiger" or "🐯" => "tiger",
            "ops_butler" or "koala" or "🐨" => "koala",
            "story_weaver" or "butterfly" or "🦋" => "butterfly",
            "soul_harbor" or "hamster" or "🐹" => "hamster",
            "chaos_spark" or "octopus" or "🐙" => "octopus",
            "group" or "team" => "group",
            _ when raw.Length <= 4 && raw.Any(ch => ch > 127) => "emoji:" + raw,
            _ => "spark"
        };
    }

    private void RenderCharacter(Canvas c, string key)
    {
        switch (key)
        {
            case "lead": // 总管 · 星焰狐管家
                Background = UiTheme.BrushHex("#251D47");
                AddPoly(c, "#F97316", "8,18 12,7 19,15");
                AddPoly(c, "#F97316", "32,18 28,7 21,15");
                AddEllipse(c, 8, 12, 24, 21, "#FB923C");
                AddEllipse(c, 11, 19, 18, 13, "#FFF7ED");
                AddEllipse(c, 14, 18, 3.2, 3.2, "#1E1B4B");
                AddEllipse(c, 22.8, 18, 3.2, 3.2, "#1E1B4B");
                AddEllipse(c, 18.2, 22.5, 3.6, 2.6, "#312E81");
                AddRect(c, 13, 32, 14, 4, 2, "#7C5CFF");
                break;

            case "pal": // 小伴 · 星河冰蓝精灵
                Background = UiTheme.BrushHex("#16284C");
                AddRect(c, 19, 5, 2, 6, 1, "#38BDF8");
                AddEllipse(c, 17.5, 3.5, 5, 5, "#818CF8");
                AddRect(c, 5.5, 16, 4, 9, 2, "#4F46E5");
                AddRect(c, 30.5, 16, 4, 9, 2, "#4F46E5");
                AddEllipse(c, 8.5, 10.5, 23, 22, "#38BDF8");
                AddEllipse(c, 12, 14.5, 16, 13, "#F0F9FF");
                AddEllipse(c, 15, 18.5, 3, 3.4, "#0F172A");
                AddEllipse(c, 22, 18.5, 3, 3.4, "#0F172A");
                AddPath(c, "#0F172A", "M 16.5,24 Q 20,27 23.5,24", 1.8);
                break;

            case "research": // 调研员 · 观星猫头鹰
                Background = UiTheme.BrushHex("#1E2246");
                AddEllipse(c, 8.5, 10, 23, 24, "#6366F1");
                AddEllipse(c, 10.5, 14, 9, 9, "#EEF2FF", "#312E81", 1.5);
                AddEllipse(c, 20.5, 14, 9, 9, "#EEF2FF", "#312E81", 1.5);
                AddEllipse(c, 13.7, 17, 2.8, 2.8, "#1E1B4B");
                AddEllipse(c, 23.7, 17, 2.8, 2.8, "#1E1B4B");
                AddPoly(c, "#FBBF24", "18,22 22,22 20,26");
                break;

            case "builder": // 实施员 · 星航工装熊
                Background = UiTheme.BrushHex("#1B2448");
                AddEllipse(c, 8, 9, 7, 7, "#8B5CF6");
                AddEllipse(c, 25, 9, 7, 7, "#8B5CF6");
                AddEllipse(c, 8.5, 11.5, 23, 21.5, "#7C3AED");
                AddPathFill(c, "#38BDF8", "M 10,15 Q 20,7 30,15 L 31,17 L 9,17 Z");
                AddEllipse(c, 14, 21, 12, 9, "#F5F3FF");
                AddEllipse(c, 14.2, 19, 2.8, 2.8, "#1E1B4B");
                AddEllipse(c, 23, 19, 2.8, 2.8, "#1E1B4B");
                AddEllipse(c, 18.2, 23, 3.6, 2.5, "#312E81");
                break;

            case "verifier": // 验证员 · 星盾熊猫
                Background = UiTheme.BrushHex("#1A2342");
                AddEllipse(c, 7.5, 8.5, 7.5, 7.5, "#0F172A");
                AddEllipse(c, 25, 8.5, 7.5, 7.5, "#0F172A");
                AddEllipse(c, 8.5, 11, 23, 22, "#F8FAFC", "#64748B", 1);
                AddEllipse(c, 11.5, 16.5, 6.2, 5.2, "#0F172A");
                AddEllipse(c, 22.3, 16.5, 6.2, 5.2, "#0F172A");
                AddEllipse(c, 13.5, 17.8, 2.2, 2.2, "#FFFFFF");
                AddEllipse(c, 24.3, 17.8, 2.2, 2.2, "#FFFFFF");
                AddEllipse(c, 18.3, 23, 3.4, 2.3, "#0F172A");
                AddPath(c, "#818CF8", "M 26,29 L 29,32 L 34,26", 2.4);
                break;

            case "planner": // 拆解员 · 极夜企鹅
                Background = UiTheme.BrushHex("#17254A");
                AddEllipse(c, 9, 8.5, 22, 25, "#1E293B");
                AddEllipse(c, 12.5, 14, 15, 18, "#F1F5F9");
                AddEllipse(c, 14.5, 16.5, 2.8, 2.8, "#0F172A");
                AddEllipse(c, 22.7, 16.5, 2.8, 2.8, "#0F172A");
                AddPoly(c, "#F59E0B", "17.2,21 22.8,21 20,24.8");
                break;

            case "writer": // 撰稿员 · 星芒橘猫
                Background = UiTheme.BrushHex("#291E45");
                AddPoly(c, "#F59E0B", "9,18 11,7 18,14");
                AddPoly(c, "#F59E0B", "31,18 29,7 22,14");
                AddEllipse(c, 8.5, 12, 23, 20.5, "#FBBF24");
                AddRect(c, 18.8, 12.5, 2.4, 4.5, 1, "#D97706");
                AddEllipse(c, 14.2, 19, 3, 3, "#1E1B4B");
                AddEllipse(c, 22.8, 19, 3, 3, "#1E1B4B");
                AddPoly(c, "#EC4899", "18.5,23 21.5,23 20,25.2");
                break;

            case "companion": // 聊天搭子 · 月兔
                Background = UiTheme.BrushHex("#271B42");
                AddEllipse(c, 12.5, 4, 5.5, 13, "#F5F3FF", "#C4B5FD", 1);
                AddEllipse(c, 22, 4, 5.5, 13, "#F5F3FF", "#C4B5FD", 1);
                AddEllipse(c, 9, 13.5, 22, 19.5, "#F5F3FF", "#C4B5FD", 1);
                AddEllipse(c, 14.5, 20, 2.8, 3, "#1E1B4B");
                AddEllipse(c, 22.7, 20, 2.8, 3, "#1E1B4B");
                AddEllipse(c, 11.5, 23, 3.8, 2.2, "#F472B6");
                AddEllipse(c, 24.7, 23, 3.8, 2.2, "#F472B6");
                break;

            case "lion": // 代码专家 · 星狮（护目镜）
                Background = UiTheme.BrushHex("#241B3E");
                AddEllipse(c, 5.5, 6.5, 29, 28, "#D97706");
                AddEllipse(c, 7.5, 8.5, 25, 24, "#F59E0B");
                AddEllipse(c, 10.5, 12, 19, 18.5, "#FDE68A");
                AddRect(c, 10.5, 12.5, 19, 4.6, 2.3, "#1E293B");
                AddEllipse(c, 12.2, 12.2, 6.4, 5.2, "#38BDF8", "#E0F2FE", 1.1);
                AddEllipse(c, 21.4, 12.2, 6.4, 5.2, "#38BDF8", "#E0F2FE", 1.1);
                AddEllipse(c, 14.5, 20, 2.6, 2.6, "#1E1B4B");
                AddEllipse(c, 22.9, 20, 2.6, 2.6, "#1E1B4B");
                AddPoly(c, "#78350F", "18,23.5 22,23.5 20,26");
                AddPath(c, "#78350F", "M 17.5,27.5 Q 20,29 22.5,27.5", 1.5);
                break;

            case "tiger": // 分析顾问 · 星虎（数据镜）
                Background = UiTheme.BrushHex("#14213D");
                AddEllipse(c, 8.5, 8.5, 6.8, 6.8, "#CBD5E1");
                AddEllipse(c, 24.7, 8.5, 6.8, 6.8, "#CBD5E1");
                AddEllipse(c, 8.5, 10.5, 23, 21.5, "#E2E8F0");
                AddRect(c, 18.8, 11.2, 2.4, 5.2, 1, "#334155");
                AddRect(c, 10, 18.5, 4.5, 2.0, 1, "#334155");
                AddRect(c, 25.5, 18.5, 4.5, 2.0, 1, "#334155");
                AddEllipse(c, 14, 18.5, 2.8, 2.8, "#0F172A");
                AddEllipse(c, 23.2, 18.5, 2.8, 2.8, "#0F172A");
                AddEllipse(c, 21.2, 16.5, 6.8, 6.8, "#2038BDF8", "#38BDF8", 1.6);
                AddPoly(c, "#475569", "18.2,23.2 21.8,23.2 20,25.6");
                AddPath(c, "#334155", "M 17.5,27.6 Q 20,26.8 22.5,27.6", 1.5);
                break;

            case "koala": // 效率助理 · 星云考拉
                Background = UiTheme.BrushHex("#1F1E46");
                AddEllipse(c, 4.5, 11, 10.5, 10.5, "#94A3B8");
                AddEllipse(c, 6.8, 13.3, 6, 6, "#E2E8F0");
                AddEllipse(c, 25, 11, 10.5, 10.5, "#94A3B8");
                AddEllipse(c, 27.2, 13.3, 6, 6, "#E2E8F0");
                AddEllipse(c, 10, 11.5, 20, 19.5, "#CBD5E1");
                AddEllipse(c, 14.2, 18.2, 2.6, 2.8, "#1E1B4B");
                AddEllipse(c, 23.2, 18.2, 2.6, 2.8, "#1E1B4B");
                AddEllipse(c, 17.8, 19.5, 4.4, 6.2, "#334155");
                AddPoly(c, "#FBBF24", "15,31.5 20,33.5 15,35.5");
                AddPoly(c, "#FBBF24", "25,31.5 20,33.5 25,35.5");
                AddEllipse(c, 18.5, 32, 3, 3, "#F59E0B");
                break;

            case "butterfly": // 学习导师 · 星蝶
                Background = UiTheme.BrushHex("#211442");
                AddEllipse(c, 5.5, 8.5, 14.5, 14, "#A855F7", "#E9D5FF", 0.9);
                AddEllipse(c, 20, 8.5, 14.5, 14, "#818CF8", "#E0E7FF", 0.9);
                AddEllipse(c, 8.5, 20, 11.5, 11.5, "#38BDF8", "#BAE6FD", 0.8);
                AddEllipse(c, 20, 20, 11.5, 11.5, "#C084FC", "#F3E8FF", 0.8);
                AddEllipse(c, 9.8, 12.2, 4.5, 4.5, "#FDE68A");
                AddEllipse(c, 25.7, 12.2, 4.5, 4.5, "#FDE68A");
                AddRect(c, 18.4, 11, 3.2, 18.5, 1.6, "#1E1B4B");
                AddPath(c, "#E9D5FF", "M 19,11 Q 15,6 13,7", 1.3);
                AddPath(c, "#E9D5FF", "M 21,11 Q 25,6 27,7", 1.3);
                break;

            case "hamster": // 生活参谋 · 仓鼠
                Background = UiTheme.BrushHex("#2B1D3F");
                AddEllipse(c, 8.5, 9, 6.5, 6.5, "#FB923C");
                AddEllipse(c, 25, 9, 6.5, 6.5, "#FB923C");
                AddEllipse(c, 7.5, 11.5, 25, 21, "#FDBA74");
                AddEllipse(c, 10.5, 17, 19, 14.5, "#FFF7ED");
                AddEllipse(c, 13.8, 18.2, 2.9, 3.1, "#1E1B4B");
                AddEllipse(c, 23.3, 18.2, 2.9, 3.1, "#1E1B4B");
                AddEllipse(c, 10.2, 21.8, 4.6, 2.8, "#FB7185");
                AddEllipse(c, 25.2, 21.8, 4.6, 2.8, "#FB7185");
                AddEllipse(c, 18.8, 21.5, 2.4, 1.8, "#EA580C");
                AddPath(c, "#9A3412", "M 17.2,24.5 Q 20,26.8 22.8,24.5", 1.6);
                AddRect(c, 12, 31.2, 16, 4.2, 2.1, "#F472B6");
                break;

            case "octopus": // 挑刺官 · 星章（墨镜）
                Background = UiTheme.BrushHex("#1D184A");
                AddEllipse(c, 9, 7.5, 22, 19.5, "#8B5CF6");
                AddEllipse(c, 6.5, 25, 6, 8, "#A78BFA");
                AddEllipse(c, 13, 26.5, 6, 8, "#C084FC");
                AddEllipse(c, 21, 26.5, 6, 8, "#C084FC");
                AddEllipse(c, 27.5, 25, 6, 8, "#A78BFA");
                AddRect(c, 10.8, 14.5, 8.2, 5.2, 1.8, "#0F172A");
                AddRect(c, 21.0, 14.5, 8.2, 5.2, 1.8, "#0F172A");
                AddRect(c, 18.8, 16.2, 2.4, 1.6, 0.8, "#38BDF8");
                AddRect(c, 12.2, 15.8, 3.2, 1.4, 0.6, "#F472B6");
                AddRect(c, 22.4, 15.8, 3.2, 1.4, 0.6, "#38BDF8");
                AddPath(c, "#FDE68A", "M 16.8,22.8 Q 20.5,25.4 23.6,22.2", 1.7);
                break;

            case "group": // 星团群聊
                Background = UiTheme.BrushHex("#1D214A");
                AddEllipse(c, 7, 11, 16, 16, "#7C5CFF");
                AddEllipse(c, 17, 13, 16, 16, "#C084FC");
                AddEllipse(c, 12, 17, 16, 16, "#38BDF8");
                break;

            default: // 灵感搭子 · 星尘小犬
                Background = UiTheme.BrushHex("#241F47");
                AddEllipse(c, 6.5, 13, 6.5, 12, "#A78BFA");
                AddEllipse(c, 27, 13, 6.5, 12, "#A78BFA");
                AddEllipse(c, 9.5, 11.5, 21, 20.5, "#C4B5FD");
                AddEllipse(c, 14.5, 19, 2.9, 2.9, "#1E1B4B");
                AddEllipse(c, 22.6, 19, 2.9, 2.9, "#1E1B4B");
                AddEllipse(c, 18.2, 23, 3.6, 2.6, "#312E81");
                break;
        }
    }

    private static void AddEllipse(Canvas c, double x, double y, double w, double h, string fill, string? stroke = null, double sw = 0)
    {
        var el = new Ellipse { Width = w, Height = h, Fill = UiTheme.BrushHex(fill) };
        if (stroke != null) { el.Stroke = UiTheme.BrushHex(stroke); el.StrokeThickness = sw; }
        Canvas.SetLeft(el, x);
        Canvas.SetTop(el, y);
        c.Children.Add(el);
    }

    private static void AddRect(Canvas c, double x, double y, double w, double h, double r, string fill)
    {
        var rc = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = UiTheme.BrushHex(fill) };
        Canvas.SetLeft(rc, x);
        Canvas.SetTop(rc, y);
        c.Children.Add(rc);
    }

    private static void AddPoly(Canvas c, string fill, string pts)
    {
        var poly = new Polygon { Fill = UiTheme.BrushHex(fill), Points = PointCollection.Parse(pts) };
        c.Children.Add(poly);
    }

    private static void AddPath(Canvas c, string stroke, string data, double thickness)
    {
        var p = new System.Windows.Shapes.Path
        {
            Stroke = UiTheme.BrushHex(stroke),
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse(data),
        };
        c.Children.Add(p);
    }

    private static void AddPathFill(Canvas c, string fill, string data)
    {
        var p = new System.Windows.Shapes.Path
        {
            Fill = UiTheme.BrushHex(fill),
            Data = Geometry.Parse(data),
        };
        c.Children.Add(p);
    }
}
