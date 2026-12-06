using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace StarBot;

/// <summary>
/// True per-pixel transparent rounded floating Desktop Pet capsule (224x78 including shadow margin).
/// </summary>
public sealed class PetWindow : Window
{
    private readonly Border _avatarHalo;
    private readonly Ellipse _moodDot;
    private readonly TextBlock _titleText;
    private readonly TextBlock _statusText;
    private readonly Border _capsule;

    public string CurrentMood { get; private set; } = "idle";
    public string CurrentStatusText => _statusText.Text;

    public event Action? WakeRequested;

    public PetWindow()
    {
        Title = "StarBot · 星穹小伴";
        Width = 236;
        Height = 88;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = true;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = UiTheme.BodyFont;

        // Place near bottom-right work area initially
        var area = SystemParameters.WorkArea;
        Left = Math.Max(20, area.Right - Width - 28);
        Top = Math.Max(20, area.Bottom - Height - 28);

        _capsule = new Border
        {
            Margin = new Thickness(8),
            Height = 72,
            CornerRadius = new CornerRadius(36),
            Background = SpatialGlass.IslandSurface(220, 198),
            BorderBrush = SpatialGlass.GlassRimBrush(92, 24),
            BorderThickness = new Thickness(1.2),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = 0.45, Color = Color.FromRgb(88, 70, 240) },
            Padding = new Thickness(12, 8, 12, 8),
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Avatar
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Status
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Drag grip

        // Wake click area (left + middle)
        var wakeButton = new Border
        {
            Background = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "点击展开置顶小窗",
        };
        var wakeRow = new DockPanel();
        var avatarWrap = new Grid { Width = 50, Height = 50, Margin = new Thickness(0, 0, 10, 0) };
        _avatarHalo = new Border
        {
            Width = 48,
            Height = 48,
            CornerRadius = new CornerRadius(17),
            Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            BorderBrush = SpatialGlass.GlassRimBrush(110, 26),
            BorderThickness = new Thickness(1.2),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.45, Color = Color.FromRgb(56, 189, 248) },
            Child = new AvatarControl("pal", 42)
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        avatarWrap.Children.Add(_avatarHalo);
        _moodDot = new Ellipse
        {
            Width = 12,
            Height = 12,
            Fill = UiTheme.Spruce,
            Stroke = Brushes.White,
            StrokeThickness = 2,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        avatarWrap.Children.Add(_moodDot);
        DockPanel.SetDock(avatarWrap, Dock.Left);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _titleText = new TextBlock
        {
            Text = "小伴在场",
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = UiTheme.InkPrimary,
        };
        _statusText = new TextBlock
        {
            Text = "点我展开小窗接着聊",
            FontSize = 11.2,
            Foreground = UiTheme.InkSecondary,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        textStack.Children.Add(_titleText);
        textStack.Children.Add(_statusText);
        wakeRow.Children.Add(avatarWrap);
        wakeRow.Children.Add(textStack);
        wakeButton.Child = wakeRow;
        wakeButton.MouseLeftButtonUp += (_, _) => WakeRequested?.Invoke();

        Grid.SetColumn(wakeButton, 0);
        Grid.SetColumnSpan(wakeButton, 2);
        grid.Children.Add(wakeButton);

        // Right drag handle (6 dots)
        var grip = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(8, 6, 4, 6),
            Cursor = System.Windows.Input.Cursors.SizeAll,
            ToolTip = "按住拖动位置",
        };
        var dots = new UniformGrid { Rows = 3, Columns = 2, Width = 10, Height = 18 };
        for (int i = 0; i < 6; i++)
        {
            dots.Children.Add(new Ellipse
            {
                Width = 3.2,
                Height = 3.2,
                Fill = UiTheme.InkMuted,
                Margin = new Thickness(1),
            });
        }
        grip.Child = dots;
        grip.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            {
                DragMove();
                e.Handled = true;
            }
        };
        Grid.SetColumn(grip, 2);
        grid.Children.Add(grip);

        _capsule.Child = grid;
        UiMotion.AttachSpring(_capsule, 1.03, 0.96);
        Content = _capsule;
    }

    public void UpdateState(bool voiceActive, bool awaitingApproval, int runningCount, bool hasDraft)
    {
        if (voiceActive)
        {
            CurrentMood = "voice";
            _moodDot.Fill = UiTheme.Lagoon;
            _capsule.BorderBrush = UiTheme.Lagoon;
            _titleText.Text = "正在和小伴通话";
            _statusText.Text = "点我展开或挂断";
        }
        else if (awaitingApproval)
        {
            CurrentMood = "waiting";
            _moodDot.Fill = UiTheme.Terracotta;
            _capsule.BorderBrush = UiTheme.Terracotta;
            _titleText.Text = "等你点头同意";
            _statusText.Text = "点我查看小队申请";
        }
        else if (runningCount > 0)
        {
            CurrentMood = "busy";
            _moodDot.Fill = UiTheme.BrushHex("#D98A2B");
            _capsule.BorderBrush = UiTheme.AmberBorder;
            _titleText.Text = "小队正在忙";
            _statusText.Text = $"{runningCount} 件任务进行中…";
        }
        else if (hasDraft)
        {
            CurrentMood = "draft";
            _moodDot.Fill = UiTheme.Spruce;
            _capsule.BorderBrush = SpatialGlass.GlassRimBrush(92, 24);
            _titleText.Text = "草稿帮你存着";
            _statusText.Text = "点我接着刚才说";
        }
        else
        {
            CurrentMood = "idle";
            _moodDot.Fill = UiTheme.Spruce;
            _capsule.BorderBrush = SpatialGlass.GlassRimBrush(92, 24);
            _titleText.Text = "星穹小伴在场";
            _statusText.Text = "点我打开小窗一起玩";
        }
    }
}
