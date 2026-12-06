using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace StarBot;

public sealed class MainWindow : Window
{
    public EngineClient Engine { get; }
    public HeadlessVoiceEngine VoiceEngine { get; }
    public PetWindow Pet { get; }
    public TrayAndHotkeyService TrayService { get; }
    public VoiceStudioWindow? VoiceWindow { get; private set; }
    private readonly bool _isAutoTest;

    public string ShellMode { get; private set; } = "main";
    public string CurrentView { get; private set; } = "role:lead";
    public string CurrentSession { get; private set; } = "main";
    public int CurrentEpoch { get; private set; }
    public string ActiveMode { get; private set; } = "chat";

    private JsonArray _roles = new();
    private JsonArray _groups = new();
    private JsonArray _recentRuns = new();
    private JsonArray _activeRuns = new();
    private JsonObject _providers = new();
    private JsonArray _apiPresets = new();
    private JsonObject _hostState = new();
    private JsonObject _subagentConfig = new();
    private readonly List<JsonObject> _conversationRuns = new();
    private JsonObject? _currentRun;
    private JsonObject? _detailRun;

    private string _directoryTab = "private"; // "private" | "groups"
    private string _workspacePath = "";
    private string _dispatchTargetRole = "writer";
    private readonly HashSet<string> _selectedMentions = new();
    private readonly Dictionary<string, string> _drafts = new();
    private string _lastRenderSignature = "";
    private bool _hasMoreHistory;
    private bool _loadingMoreHistory;
    private int _openConversationGen;
    private JsonArray _currentSessionsList = new();
    private Rect _savedMainBounds = new(120, 80, 1260, 850);

    // Layout Containers
    private readonly ColumnDefinition _railCol;
    private readonly ColumnDefinition _sidebarCol;
    private readonly ColumnDefinition _drawerCol;
    private readonly Border _compactTopBar;
    private readonly TextBlock _compactTitle;
    private readonly Border _inboxBadge;
    private readonly TextBlock _inboxCountText;

    // Sidebar Controls
    private readonly TextBox _searchBox;
    private readonly Button _tabPrivateBtn;
    private readonly Button _tabGroupsBtn;
    private readonly StackPanel _contactsList;
    private readonly StackPanel _recentList;
    private readonly Ellipse _liveStatusDot;
    private readonly TextBlock _liveStatusText;

    // Stage Header
    private readonly Border _headerAvatarHost;
    private readonly WrapPanel _stageRightActions;
    private readonly Button _voiceTopBtn;
    private readonly Border _liveVoiceBar;
    private readonly TextBlock _liveVoiceText;
    private readonly TextBlock _stageTitle;
    private readonly TextBlock _stageSubtitle;
    private readonly Button _sessionPickerBtn;
    private readonly Popup _sessionPopup;
    private readonly StackPanel _sessionListStack;
    private readonly Button _teamGroupBtn;
    private readonly Button _deleteSessionBtn;
    private readonly Button _resetCtxBtn;

    // Stage Messages & Spatial Glass Containers
    private readonly Grid _rootGrid;
    private readonly Grid _stageHost;
    private readonly StarfieldBackdrop _starfield;
    private readonly ScrollViewer _messagesScroll;
    private readonly StackPanel _messagesPanel;
    private readonly Border _toastCard;
    private readonly Border _toastIconHost;
    private readonly TextBlock _toastText;
    private readonly DispatcherTimer _toastTimer;
    private readonly StackPanel _inChatMagicBar;

    // Right Slide-in Drawer (Details / Deliverable / Inbox)
    private readonly Border _rightDrawer;
    private readonly TextBlock _drawerTitle;
    private readonly StackPanel _drawerTabsRow;
    private readonly Button _drawerMembersTab;
    private readonly Button _drawerResultTab;
    private readonly ScrollViewer _drawerScroll;
    private readonly StackPanel _drawerContent;
    private string _drawerKind = ""; // "" | "details" | "inbox"
    private bool _drawerShowResult = true;

    // Composer Controls
    private readonly Border _machinePanel;
    private readonly ComboBox _machineToolCombo;
    private readonly TextBox _machinePathInput;
    private readonly CheckBox _machineOverwriteCheck;
    private readonly Button _workspaceBtn;

    private readonly TextBox _promptInput;
    private readonly TextBlock _promptPlaceholder;
    private readonly WrapPanel _attachmentsBar;
    private readonly Button _attachBtn;
    private readonly Button _contextRefBtn;
    private readonly Button _webSearchBtn;
    private bool _webSearchEnabled;
    private readonly Button _computerUseBtn;
    private bool _computerUseEnabled;
    private readonly Button _stopRunBtn;
    private readonly Border _dropOverlay;
    private readonly Button _modeMenuBtn;
    private readonly Popup _modePopup;
    private readonly ComboBox _dispatchRoleCombo;
    private readonly WrapPanel _mentionsBar;
    private readonly Button _accessMenuBtn;
    private readonly Popup _accessPopup;
    private readonly CheckBox _sessionLocalCheck;
    private readonly CheckBox _localModelCheck;
    private readonly CheckBox _cloudToolsCheck;
    private readonly CheckBox _allowEditsCheck;
    private readonly Button _sendBtn;
    private readonly Button _voiceInputBtn;
    private readonly Border _voiceBar;
    private readonly Ellipse _voicePulseDot;
    private readonly Rectangle[] _voiceWaveBars;
    private readonly TextBlock _voiceStatusText;
    private readonly Button _voiceCancelBtn;
    private readonly Button _voiceDoneBtn;
    private readonly Button _voiceSendBtn;
    private readonly NativeMicRecorder _micRecorder = new();
    private bool _voiceTranscribing;
    private double _voiceSmoothLevel;
    private readonly TextBlock _scopeFootText;

    private sealed record PendingAttachment(
        string Id,
        string Name,
        string Kind,
        string Mime,
        string SizeLabel,
        string Note,
        BitmapSource? Thumbnail,
        byte[]? RawBytes);

    private readonly List<PendingAttachment> _pendingAttachments = new();
    private readonly Dictionary<string, BitmapImage> _attachmentImageCache = new();
    private readonly Dictionary<string, byte[]> _attachmentBytesCache = new();

    // Per-Conversation Message Queue (支持回复进行中连续排队发送，上一条结束后自动衔接上下文续发)
    private sealed record QueuedMessage(
        string Id,
        string Room,
        string Session,
        int Epoch,
        string Mode,
        string RoleId,
        string Prompt,
        string DisplayText,
        bool Local,
        bool AllowCloudTools,
        bool AllowWorkspaceEdits,
        bool WebSearch,
        bool ComputerUse,
        bool LeadRouting,
        List<PendingAttachment> Attachments);

    private readonly Dictionary<string, List<QueuedMessage>> _queuedByConv = new();
    private readonly HashSet<string> _flushingConvKeys = new();
    private readonly Border _queueBar;
    private readonly TextBlock _queueTitleText;
    private readonly StackPanel _queueItemsStack;
    private string _sendBtnVisualTag = "send";

    // Floating Starlight Meter HUD
    private readonly Border _meterHandle;
    private readonly Popup _meterPopup;
    private readonly Border _meterCard;
    private readonly Button _meterUsageTabBtn;
    private readonly Button _meterModelTabBtn;
    private readonly StackPanel _meterUsagePane;
    private readonly StackPanel _meterModelPane;
    private bool _meterShowModel;

    // Brand Crest Starry Command Hub (左上角星穹中枢浮层 · 点击或 Ctrl+K 呼出)
    private Border? _brandCrest;
    private Popup? _starryHubPopup;
    private Border? _starryHubCard;
    private TextBlock? _hubStatusText;
    private TextBlock? _hubCuSubText;
    private Border? _hubCuTile;
    private TextBlock? _hubWsSubText;

    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _searchDebounceTimer;
    private readonly DispatcherTimer _typewriterTimer;
    private JsonArray _searchHistoryHits = new();
    private string _searchLastQuery = "";
    private bool _pollInFlight;

    // 零闪烁增量渲染状态与 25ms 匀速打字机句柄
    private readonly Dictionary<string, FrameworkElement> _renderedTurnNodes = new();
    private readonly Dictionary<string, string> _renderedTurnSignatures = new();
    private readonly List<string> _renderedTurnOrder = new();
    private readonly HashSet<string> _animatedTurnIds = new();
    private string _renderedStageHeaderSig = "";
    private UIElement? _trailingEpochDivider;
    private string? _justSentRunId;

    private string? _streamRunId;
    private string _streamMode = ""; // "single" | "group"
    private string? _streamGroupRoleId;
    private int _streamGroupSpokenCount;
    private StackPanel? _streamCardStack;
    private StackPanel? _streamBodyHost;
    private TextBlock? _streamTextBlock;
    private Border? _streamLiveBadge;
    private Border? _streamProvenanceHost;
    private string _streamPrimaryRoleId = "lead";
    private string _streamTargetText = "";
    private int _streamShownLen;
    private double _streamCharBudget;
    private bool _streamFinalizing;
    private JsonObject? _streamPendingFinalRun;

    // 自动化验收诊断计数（验证流式吐字期间零全量重建、零闪烁）
    public int FullMessageRebuildCountForTest { get; private set; }
    public int InPlaceStreamUpdateCountForTest { get; private set; }
    public int TypewriterTickAdvanceCountForTest { get; private set; }
    public string ActiveStreamDisplayedTextForTest => _streamTextBlock?.Text ?? "";
    public bool IsTypewriterRunningForTest => _typewriterTimer.IsEnabled;

    public MainWindow(EngineClient engine, bool isAutoTest = false)
    {
        Engine = engine;
        _isAutoTest = isAutoTest;
        VoiceEngine = new HeadlessVoiceEngine(engine);
        Pet = new PetWindow();
        Pet.WakeRequested += () => BringToFrontAndFocus(preferCompact: true);
        TrayService = new TrayAndHotkeyService(this, engine.DataDir, disableForAutomatedTest: isAutoTest);
        TrayService.OpenMainRequested += () => Dispatcher.Invoke(() => BringToFrontAndFocus(preferCompact: false));
        TrayService.ToggleQuickWakeRequested += () => Dispatcher.Invoke(() =>
        {
            if (IsVisible && IsActive && WindowState != WindowState.Minimized)
            {
                Hide();
            }
            else
            {
                BringToFrontAndFocus(preferCompact: false);
            }
        });
        TrayService.OpenVoiceRequested += () => Dispatcher.Invoke(async () =>
        {
            BringToFrontAndFocus(preferCompact: false);
            await OpenVoiceStudioAsync();
        });
        TrayService.OpenPetRequested += () => Dispatcher.Invoke(() => SetShellMode("pet"));
        TrayService.ExitRequested += () => Dispatcher.Invoke(ForceRealExit);

        Title = "StarBot · 星穹小伴";
        Width = 1260;
        Height = 850;
        MinWidth = 860;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = UiTheme.BrushHex("#080C1B");
        FontFamily = UiTheme.BodyFont;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        UseLayoutRounding = true;

        // Custom borderless native WindowChrome (zero white system titlebar!)
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 34,
            CornerRadius = new CornerRadius(14),
            GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = new Thickness(6),
            UseAeroCaptionButtons = false,
        });

        var outerFrame = new Border
        {
            Background = UiTheme.WarmPaper,
            BorderBrush = SpatialGlass.GlassRimBrush(62, 18),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
        };

        var outerHost = new Grid { ClipToBounds = true };
        _starfield = new StarfieldBackdrop(64);
        outerHost.Children.Add(_starfield);
        outerHost.MouseMove += (_, e) =>
        {
            if (outerHost.ActualWidth < 2 || outerHost.ActualHeight < 2) return;
            var pt = e.GetPosition(outerHost);
            double nx = (pt.X / outerHost.ActualWidth - 0.5) * 2.0;
            double ny = (pt.Y / outerHost.ActualHeight - 0.5) * 2.0;
            _starfield.SetParallax(nx, ny);
        };
        outerHost.MouseLeave += (_, _) => _starfield.SetParallax(0, 0);

        var rootGrid = new Grid();
        _rootGrid = rootGrid;
        _railCol = new ColumnDefinition { Width = new GridLength(76) };
        _sidebarCol = new ColumnDefinition { Width = new GridLength(288) };
        var stageCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
        _drawerCol = new ColumnDefinition { Width = new GridLength(0) };
        rootGrid.ColumnDefinitions.Add(_railCol);
        rootGrid.ColumnDefinitions.Add(_sidebarCol);
        rootGrid.ColumnDefinitions.Add(stageCol);
        rootGrid.ColumnDefinitions.Add(_drawerCol);

        // =====================================================================
        // COLUMN 0: Floating Spatial Glass Navigation Rail Island
        // =====================================================================
        var railBorder = new Border
        {
            Background = SpatialGlass.IslandSurface(196, 172),
            BorderBrush = SpatialGlass.GlassRimBrush(52, 14),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Margin = new Thickness(10, 10, 0, 10),
            Padding = new Thickness(6, 12, 6, 12),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = 0.34, Color = Color.FromRgb(3, 6, 18) },
        };
        var railDock = new DockPanel();

        // Brand Star Crest at Top（可点击的星穹中枢快捷指令台 · 支持 Ctrl+K）
        var crestGlow = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.58, Color = Color.FromRgb(124, 92, 255) };
        var crest = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(12),
            Background = UiTheme.NebulaGradient,
            BorderBrush = new SolidColorBrush(Color.FromArgb(120, 210, 198, 255)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 2, 0, 16),
            Cursor = Cursors.Hand,
            ToolTip = "✦ 星穹控制中枢（点击打开快捷面板 · 快捷键 Ctrl+K）",
            Effect = crestGlow,
            Child = UiTheme.CreateVectorIcon("sparkles", Brushes.White, 19),
        };
        WindowChrome.SetIsHitTestVisibleInChrome(crest, true);
        UiMotion.AttachSpring(crest, 1.07, 0.94);
        crest.MouseEnter += (_, _) => crestGlow.BlurRadius = 20;
        crest.MouseLeave += (_, _) => crestGlow.BlurRadius = 14;
        crest.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            ToggleStarryHub();
        };
        _brandCrest = crest;
        DockPanel.SetDock(crest, Dock.Top);
        railDock.Children.Add(crest);

        var railBottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        Button? moreNavBtn = null;
        moreNavBtn = CreateRailButton("⚙️", "更多", () =>
        {
            var cm = new ContextMenu
            {
                Background = UiTheme.CardWhite,
                Foreground = UiTheme.InkPrimary,
                BorderBrush = UiTheme.LineStrong,
            };
            var mApi = new MenuItem { Header = "🔑 配置官方 API 与模型（选厂商填 Key 即用）", Foreground = UiTheme.Lagoon };
            mApi.Click += (_, _) => OpenRoleEditor(createNew: false, preferApiMode: true);
            var mExt = new MenuItem { Header = "🔌 扩展中心（外部 MCP · Skills · 本地知识库）", Foreground = UiTheme.InkPrimary };
            mExt.Click += (_, _) => OpenExtensionsCenter("mcp");
            var mAutoJobs = new MenuItem { Header = "⏰ 定时自动化与文件夹监听值守", Foreground = UiTheme.InkPrimary };
            mAutoJobs.Click += (_, _) => OpenAutomationCenter();
            var mSafety = new MenuItem { Header = "🛡️ 文件 Diff 回滚 · 权限白名单 · 审计日志", Foreground = UiTheme.InkPrimary };
            mSafety.Click += (_, _) => OpenSafetyCenter("diff");
            var mRelay = new MenuItem { Header = "📡 平板与云端关机接力设置", Foreground = UiTheme.InkPrimary };
            mRelay.Click += (_, _) => OpenRelayDialog();
            var mGuide = new MenuItem { Header = "🧭 30 秒新手玩法指南", Foreground = UiTheme.InkPrimary };
            mGuide.Click += (_, _) => OpenQuickGuide();
            var mMem = new MenuItem { Header = "🧠 小伴记忆本（查看与管理）", Foreground = UiTheme.InkPrimary };
            mMem.Click += (_, _) => OpenMemoryBook();
            var mRole = new MenuItem { Header = "✏️ 编辑小伙伴人设与高级连接", Foreground = UiTheme.InkPrimary };
            mRole.Click += (_, _) => OpenRoleEditor(createNew: false, preferApiMode: false);
            var mTray = new MenuItem
            {
                Header = "📌 点关闭时收进右下角托盘",
                IsCheckable = true,
                IsChecked = TrayService.MinimizeToTray,
                Foreground = UiTheme.InkPrimary,
            };
            mTray.Click += (_, _) => TrayService.SetMinimizeToTray(mTray.IsChecked);
            string hkLabel = string.IsNullOrEmpty(TrayService.ActiveHotkeyLabel) ? "Alt+Space" : TrayService.ActiveHotkeyLabel;
            var mHk = new MenuItem
            {
                Header = $"⚡ 全局随时唤起快捷键（{hkLabel}）",
                IsCheckable = true,
                IsChecked = TrayService.GlobalHotkeyEnabled,
                Foreground = UiTheme.InkPrimary,
            };
            mHk.Click += (_, _) => TrayService.SetGlobalHotkeyEnabled(mHk.IsChecked);
            var mAuto = new MenuItem
            {
                Header = "🚀 开机自动启动星穹小伴",
                IsCheckable = true,
                IsChecked = TrayService.IsAutoStartEnabled(),
                Foreground = UiTheme.InkPrimary,
            };
            mAuto.Click += (_, _) =>
            {
                if (!TrayService.SetAutoStart(mAuto.IsChecked))
                {
                    ShowNotice("暂时未能修改开机自启设置。");
                }
            };
            var mMach = new MenuItem { Header = "🧰 电脑文件夹工具（进阶）", Foreground = UiTheme.InkSecondary };
            mMach.Click += async (_, _) => await OpenConversationAsync("machine");
            var mExit = new MenuItem { Header = "✖ 彻底退出星穹小伴", Foreground = UiTheme.DangerText };
            mExit.Click += (_, _) => ForceRealExit();
            cm.Items.Add(mApi);
            cm.Items.Add(mExt);
            cm.Items.Add(mAutoJobs);
            cm.Items.Add(mSafety);
            cm.Items.Add(mRelay);
            cm.Items.Add(mGuide);
            cm.Items.Add(mMem);
            cm.Items.Add(mRole);
            cm.Items.Add(new Separator());
            cm.Items.Add(mTray);
            cm.Items.Add(mHk);
            cm.Items.Add(mAuto);
            cm.Items.Add(new Separator());
            cm.Items.Add(mMach);
            cm.Items.Add(mExit);
            cm.PlacementTarget = moreNavBtn;
            cm.IsOpen = true;
        });
        railBottom.Children.Add(moreNavBtn);
        DockPanel.SetDock(railBottom, Dock.Bottom);
        railDock.Children.Add(railBottom);

        var railTopStack = new StackPanel();
        railTopStack.Children.Add(CreateRailButton("💬", "主台", async () =>
        {
            if (CurrentView == "machine") await OpenConversationAsync("role:lead");
            SetDrawer("");
        }));

        railTopStack.Children.Add(CreateRailButton("🔌", "扩展", () => OpenExtensionsCenter("mcp")));
        railTopStack.Children.Add(CreateRailButton("⏰", "自动", OpenAutomationCenter));
        railTopStack.Children.Add(CreateRailButton("🛡️", "变更", () => OpenSafetyCenter("diff")));
        railTopStack.Children.Add(CreateRailButton("🌐", "浏览", OpenBrowserCenter));
        railTopStack.Children.Add(CreateRailButton("🧠", "记忆", OpenMemoryBook));

        var inboxGrid = new Grid();
        inboxGrid.Children.Add(CreateRailButton("📋", "进度", () => SetDrawer(_drawerKind == "inbox" ? "" : "inbox")));
        _inboxCountText = new TextBlock { Text = "0", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
        _inboxBadge = new Border
        {
            Background = UiTheme.NebulaGradient,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(5, 1, 5, 1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 4, 0),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = _inboxCountText,
        };
        inboxGrid.Children.Add(_inboxBadge);
        railTopStack.Children.Add(inboxGrid);
        railDock.Children.Add(railTopStack);

        railBorder.Child = railDock;
        Grid.SetColumn(railBorder, 0);
        rootGrid.Children.Add(railBorder);

        // =====================================================================
        // COLUMN 1: Floating Spatial Glass Contacts & Recent Island
        // =====================================================================
        var sidebarBorder = new Border
        {
            Background = SpatialGlass.IslandSurface(184, 160),
            BorderBrush = SpatialGlass.GlassRimBrush(54, 14),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Margin = new Thickness(8, 10, 6, 10),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Opacity = 0.34, Color = Color.FromRgb(3, 6, 18) },
        };
        var sideGrid = new Grid();
        sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Title + Add
        sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search + Tabs
        sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Contacts
        sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Recent
        sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Live Footer

        var sideHead = new DockPanel { Margin = new Thickness(16, 12, 14, 8) };
        var addMenuBtn = UiTheme.CreatePillButton("＋", quiet: false);
        addMenuBtn.Padding = new Thickness(10, 3, 10, 3);
        addMenuBtn.ToolTip = "新建专员角色或群聊";
        addMenuBtn.Click += (_, _) =>
        {
            var cm = new ContextMenu
            {
                Background = UiTheme.CardWhite,
                Foreground = UiTheme.InkPrimary,
                BorderBrush = UiTheme.LineStrong,
            };
            var m1 = new MenuItem { Header = "＋ 新建小队专员角色", Foreground = UiTheme.InkPrimary };
            m1.Click += (_, _) => OpenRoleEditor(true);
            var m2 = new MenuItem { Header = "＋ 新建星团群聊", Foreground = UiTheme.InkPrimary };
            m2.Click += (_, _) => OpenGroupEditor(null);
            cm.Items.Add(m1);
            cm.Items.Add(m2);
            cm.PlacementTarget = addMenuBtn;
            cm.IsOpen = true;
        };
        WindowChrome.SetIsHitTestVisibleInChrome(addMenuBtn, true);
        DockPanel.SetDock(addMenuBtn, Dock.Right);
        sideHead.Children.Add(addMenuBtn);
        var brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        brandRow.Children.Add(new TextBlock
        {
            Text = "StarBot",
            FontSize = 17.5,
            FontWeight = FontWeights.Bold,
            Foreground = UiTheme.InkPrimary,
            VerticalAlignment = VerticalAlignment.Center,
        });
        brandRow.Children.Add(new TextBlock
        {
            Text = "· 星穹小伴",
            FontSize = 11.8,
            FontWeight = FontWeights.Medium,
            Foreground = UiTheme.InkMuted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 2, 0, 0),
        });
        sideHead.Children.Add(brandRow);
        Grid.SetRow(sideHead, 0);
        sideGrid.Children.Add(sideHead);

        var filterStack = new StackPanel { Margin = new Thickness(14, 0, 14, 8) };
        var searchHost = new Grid();
        _searchBox = UiTheme.CreateInputBox("搜伙伴或历史聊天记录…");
        var searchPlaceholder = new TextBlock
        {
            Text = "🔍 搜伙伴或历史聊天记录…",
            FontSize = 12.2,
            Foreground = UiTheme.InkMuted,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(11, 0, 10, 0),
        };
        _searchBox.TextChanged += (_, _) =>
        {
            string rawQ = _searchBox.Text.Trim();
            searchPlaceholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            RenderContacts();
            if (string.IsNullOrEmpty(rawQ))
            {
                _searchDebounceTimer?.Stop();
                _searchHistoryHits = new JsonArray();
                _searchLastQuery = "";
                RenderContacts();
            }
            else if (_searchDebounceTimer != null)
            {
                _searchDebounceTimer.Stop();
                _searchDebounceTimer.Start();
            }
        };
        searchHost.Children.Add(_searchBox);
        searchHost.Children.Add(searchPlaceholder);
        filterStack.Children.Add(searchHost);

        var tabsWrap = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _tabPrivateBtn = UiTheme.CreatePillButton("私聊", primary: true);
        _tabPrivateBtn.Margin = new Thickness(0, 0, 6, 0);
        _tabPrivateBtn.Click += (_, _) => { _directoryTab = "private"; UpdateDirectoryTabs(); RenderContacts(); };

        _tabGroupsBtn = UiTheme.CreatePillButton("群聊");
        _tabGroupsBtn.Margin = new Thickness(0, 0, 6, 0);
        _tabGroupsBtn.Click += (_, _) => { _directoryTab = "groups"; UpdateDirectoryTabs(); RenderContacts(); };

        var newGroupQuickBtn = UiTheme.CreatePillButton("＋ 建群", quiet: true);
        newGroupQuickBtn.Foreground = UiTheme.Lagoon;
        newGroupQuickBtn.Click += (_, _) => OpenGroupEditor(null);

        tabsWrap.Children.Add(_tabPrivateBtn);
        tabsWrap.Children.Add(_tabGroupsBtn);
        tabsWrap.Children.Add(newGroupQuickBtn);
        filterStack.Children.Add(tabsWrap);
        Grid.SetRow(filterStack, 1);
        sideGrid.Children.Add(filterStack);

        _contactsList = new StackPanel { Margin = new Thickness(10, 0, 10, 8) };
        var contactsScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _contactsList,
        };
        Grid.SetRow(contactsScroll, 2);
        sideGrid.Children.Add(contactsScroll);

        var recentBox = new Border
        {
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(12, 8, 12, 6),
        };
        var recentOuter = new StackPanel();
        recentOuter.Children.Add(new TextBlock
        {
            Text = "最近会话",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.InkMuted,
            Margin = new Thickness(2, 0, 0, 4),
        });
        _recentList = new StackPanel();
        recentOuter.Children.Add(_recentList);
        recentBox.Child = recentOuter;
        Grid.SetRow(recentBox, 3);
        sideGrid.Children.Add(recentBox);

        var sideFooter = new Border
        {
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 9, 14, 9),
        };
        var envRow = new StackPanel { Orientation = Orientation.Horizontal };
        _liveStatusDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = UiTheme.BrushHex("#818CF8"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0),
            Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Color = Color.FromRgb(129, 140, 248), Opacity = 0.9 },
        };
        _liveStatusText = new TextBlock
        {
            Text = "星穹工作台在线",
            FontSize = 11.5,
            Foreground = UiTheme.InkSecondary,
            VerticalAlignment = VerticalAlignment.Center,
        };
        envRow.Children.Add(_liveStatusDot);
        envRow.Children.Add(_liveStatusText);
        sideFooter.Child = envRow;
        Grid.SetRow(sideFooter, 4);
        sideGrid.Children.Add(sideFooter);

        sidebarBorder.Child = sideGrid;
        Grid.SetColumn(sidebarBorder, 1);
        rootGrid.Children.Add(sidebarBorder);

        // =====================================================================
        // COLUMN 2: Open Spatial Starfield Conversation Stage
        // =====================================================================
        var stageHost = new Grid { ClipToBounds = true };
        _stageHost = stageHost;

        var stageGrid = new Grid();
        stageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Window Caption + Compact Bar
        stageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Room Header
        stageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Messages
        stageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Composer + Meter

        // Top Window Caption Row (Seamless Starry Titlebar + Compact Controls + Min/Max/Close)
        var captionDock = new DockPanel { Height = 34, Margin = new Thickness(14, 2, 6, 0) };

        var winBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var minBtn = CreateCaptionButton("—", false, () => WindowState = WindowState.Minimized);
        var maxBtn = CreateCaptionButton("□", false, () =>
        {
            if (ShellMode == "compact") SetShellMode("main");
            else WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        });
        var closeBtn = CreateCaptionButton("✕", true, Close);
        winBtns.Children.Add(minBtn);
        winBtns.Children.Add(maxBtn);
        winBtns.Children.Add(closeBtn);
        DockPanel.SetDock(winBtns, Dock.Right);
        captionDock.Children.Add(winBtns);

        _compactTopBar = new Border { Visibility = Visibility.Collapsed };
        var compactRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _compactTitle = new TextBlock
        {
            Text = "✦ 小伴置顶小窗",
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Lagoon,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        var compactVoiceBtn = UiTheme.CreatePillButton("语音", lagoon: true);
        compactVoiceBtn.Padding = new Thickness(9, 2, 9, 2);
        compactVoiceBtn.Margin = new Thickness(0, 0, 5, 0);
        compactVoiceBtn.Click += async (_, _) => await OpenVoiceStudioAsync();
        WindowChrome.SetIsHitTestVisibleInChrome(compactVoiceBtn, true);

        var compactPetBtn = UiTheme.CreatePillButton("收为小伴");
        compactPetBtn.Padding = new Thickness(9, 2, 9, 2);
        compactPetBtn.Margin = new Thickness(0, 0, 5, 0);
        compactPetBtn.Click += (_, _) => SetShellMode("pet");
        WindowChrome.SetIsHitTestVisibleInChrome(compactPetBtn, true);

        var compactMainBtn = UiTheme.CreatePillButton("主窗口 ↗");
        compactMainBtn.Padding = new Thickness(9, 2, 9, 2);
        compactMainBtn.Click += (_, _) => SetShellMode("main");
        WindowChrome.SetIsHitTestVisibleInChrome(compactMainBtn, true);

        compactRow.Children.Add(_compactTitle);
        compactRow.Children.Add(compactVoiceBtn);
        compactRow.Children.Add(compactPetBtn);
        compactRow.Children.Add(compactMainBtn);
        _compactTopBar.Child = compactRow;
        captionDock.Children.Add(_compactTopBar);

        Grid.SetRow(captionDock, 0);
        stageGrid.Children.Add(captionDock);

        // 极简清爽单行空间玻璃顶栏（将原先两排 8 颗杂乱按钮精简为 1 排高透气顶栏）
        var roomHeaderBorder = new Border
        {
            Background = SpatialGlass.IslandSurface(184, 158),
            BorderBrush = SpatialGlass.GlassRimBrush(54, 14),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Margin = new Thickness(14, 3, 14, 4),
            Padding = new Thickness(14, 8, 14, 8),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.24, Color = Color.FromRgb(3, 6, 18) },
        };
        var roomHeadStack = new StackPanel();
        var topIdentityDock = new DockPanel();

        var rightActions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _stageRightActions = rightActions;

        var voiceTopBtn = UiTheme.CreatePillButton("", lagoon: true);
        voiceTopBtn.Content = UiTheme.CreateIconText("phone", "打电话", UiTheme.Lagoon, UiTheme.Lagoon, 12.5, 12.2, FontWeights.SemiBold);
        voiceTopBtn.Padding = new Thickness(11, 5, 11, 5);
        _voiceTopBtn = voiceTopBtn;
        voiceTopBtn.Margin = new Thickness(0, 0, 6, 0);
        voiceTopBtn.ToolTip = "像用手机一样直接给小伴打语音电话";
        voiceTopBtn.Click += async (_, _) => await OpenVoiceStudioAsync();

        var petTopBtn = UiTheme.CreatePillButton("", quiet: true);
        petTopBtn.Content = UiTheme.CreateIconText("planet", "小宠物", UiTheme.InkSecondary, UiTheme.InkSecondary, 13, 12);
        petTopBtn.Padding = new Thickness(9, 5, 9, 5);
        petTopBtn.Margin = new Thickness(0, 0, 4, 0);
        petTopBtn.ToolTip = "把窗口缩小成一个可爱的 3D 悬浮桌面小宠";
        petTopBtn.Click += (_, _) => SetShellMode("pet");

        _teamGroupBtn = UiTheme.CreatePillButton("", quiet: true);
        _teamGroupBtn.Content = UiTheme.CreateIconText("team", "组小队", UiTheme.InkSecondary, UiTheme.InkSecondary, 13, 12);
        _teamGroupBtn.Padding = new Thickness(9, 5, 9, 5);
        _teamGroupBtn.Margin = new Thickness(0, 0, 4, 0);
        _teamGroupBtn.ToolTip = "让小队长帮你挑几位合适的小伙伴拉个新群聊";
        _teamGroupBtn.Click += (_, _) =>
        {
            _promptInput.Text = "请按我的目标挑合适的成员建一个群：";
            _promptInput.Focus();
            _promptInput.CaretIndex = _promptInput.Text.Length;
        };

        var detailsTopBtn = UiTheme.CreatePillButton("", quiet: true);
        detailsTopBtn.Content = UiTheme.CreateIconText("layers", "成员与作品", UiTheme.InkSecondary, UiTheme.InkSecondary, 13, 12);
        detailsTopBtn.Padding = new Thickness(9, 5, 9, 5);
        detailsTopBtn.ToolTip = "查看小队成员阵容和帮我做好的完整成品";
        detailsTopBtn.Click += (_, _) =>
        {
            _detailRun = _currentRun;
            _drawerShowResult = false;
            SetDrawer(_drawerKind == "details" ? "" : "details");
        };
        rightActions.Children.Add(voiceTopBtn);
        rightActions.Children.Add(petTopBtn);
        rightActions.Children.Add(_teamGroupBtn);
        rightActions.Children.Add(detailsTopBtn);
        DockPanel.SetDock(rightActions, Dock.Right);
        topIdentityDock.Children.Add(rightActions);

        // 会话切换器直接轻巧嵌在角色标题旁；新建话题 / 忘掉上文 / 删除话题收纳进下拉面板，主画面彻底清爽
        _sessionPickerBtn = UiTheme.CreatePillButton("1 · 最初的会话 ▾");
        _sessionPickerBtn.FontSize = 11.4;
        _sessionPickerBtn.Foreground = UiTheme.InkSecondary;
        _sessionPickerBtn.Background = UiTheme.BrushHex("#151F42");
        _sessionPickerBtn.BorderBrush = UiTheme.BrushHex("#2A3970");
        _sessionPickerBtn.Padding = new Thickness(9, 2.5, 9, 2.5);
        _sessionPickerBtn.Margin = new Thickness(9, 0, 0, 0);
        _sessionPickerBtn.VerticalAlignment = VerticalAlignment.Center;
        _sessionPickerBtn.ToolTip = "切换话题、开启新话题或管理当前对话上下文";

        _sessionListStack = new StackPanel();
        var newSessionBtn = UiTheme.CreatePillButton("", lagoon: true);
        newSessionBtn.Content = UiTheme.CreateIconText("plus", "开启新话题", UiTheme.Lagoon, UiTheme.Lagoon, 12, 12, FontWeights.SemiBold);
        newSessionBtn.Padding = new Thickness(10, 6, 10, 6);
        newSessionBtn.Margin = new Thickness(2, 2, 2, 8);
        newSessionBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        newSessionBtn.Click += async (_, _) =>
        {
            _sessionPopup.IsOpen = false;
            await ChangeSessionAsync("new");
        };

        _resetCtxBtn = UiTheme.CreatePillButton("", quiet: true);
        _resetCtxBtn.Content = UiTheme.CreateIconText("broom", "忘掉上文", UiTheme.InkSecondary, UiTheme.InkSecondary, 12, 11.6);
        _resetCtxBtn.Padding = new Thickness(9, 5, 9, 5);
        _resetCtxBtn.ToolTip = "保留聊天记录，但让小伙伴从下面开始忘掉之前的话题重新聊";
        _resetCtxBtn.Click += async (_, _) =>
        {
            _sessionPopup.IsOpen = false;
            await ChangeSessionAsync("reset");
        };

        _deleteSessionBtn = UiTheme.CreatePillButton("", quiet: true);
        _deleteSessionBtn.Content = UiTheme.CreateIconText("trash", "删掉话题", UiTheme.DangerText, UiTheme.DangerText, 12, 11.6);
        _deleteSessionBtn.Padding = new Thickness(9, 5, 9, 5);
        _deleteSessionBtn.ToolTip = "把当前这个话题和里面的聊天记录删掉";
        _deleteSessionBtn.Click += async (_, _) =>
        {
            _sessionPopup.IsOpen = false;
            await DeleteSessionAsync(CurrentSession);
        };

        var compactCtxBtn = UiTheme.CreatePillButton("🗜 压缩", quiet: true);
        compactCtxBtn.Padding = new Thickness(7, 5, 7, 5);
        compactCtxBtn.FontSize = 11.4;
        compactCtxBtn.Foreground = UiTheme.Lagoon;
        compactCtxBtn.ToolTip = "把本会话长历史压缩为轻量纪要，释放上下文窗口继续干活";
        compactCtxBtn.Click += async (_, _) =>
        {
            _sessionPopup.IsOpen = false;
            try
            {
                var res = await Engine.PostAsync("/api/sessions", new JsonObject
                {
                    ["room"] = CurrentView,
                    ["session"] = CurrentSession,
                    ["action"] = "compact",
                });
                int n = res["archived_turns"]?.GetValue<int>() ?? 0;
                await OpenConversationAsync(CurrentView, CurrentSession);
                ShowNotice($"🗜 已将前 {n} 轮对话压缩为轻量上下文纪要，可继续无缝工作。", "info");
            }
            catch (Exception ex) { ShowNotice(ex.Message); }
        };

        var sessFooterGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(2, 6, 2, 1) };
        sessFooterGrid.Children.Add(compactCtxBtn);
        sessFooterGrid.Children.Add(_resetCtxBtn);
        sessFooterGrid.Children.Add(_deleteSessionBtn);

        var sessPopBody = new StackPanel();
        sessPopBody.Children.Add(newSessionBtn);
        sessPopBody.Children.Add(new ScrollViewer
        {
            MaxHeight = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _sessionListStack,
        });
        sessPopBody.Children.Add(new Border
        {
            Height = 1,
            Background = UiTheme.BrushHex("#253466"),
            Margin = new Thickness(6, 7, 6, 2),
        });
        sessPopBody.Children.Add(sessFooterGrid);

        var sessPopCard = new Border
        {
            Background = UiTheme.BrushHex("#F5101730"),
            BorderBrush = UiTheme.BrushHex("#3E539C"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(8),
            MinWidth = 264,
            MaxWidth = 340,
            Margin = new Thickness(0, 6, 0, 0),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.65, Color = Color.FromRgb(2, 5, 16) },
            Child = sessPopBody,
        };
        _sessionPopup = new Popup
        {
            AllowsTransparency = true,
            Placement = PlacementMode.Bottom,
            PlacementTarget = _sessionPickerBtn,
            StaysOpen = false,
            Child = sessPopCard,
        };
        _sessionPickerBtn.Click += (_, _) =>
        {
            _sessionPopup.IsOpen = !_sessionPopup.IsOpen;
            if (_sessionPopup.IsOpen) UiMotion.PopOpen(sessPopCard);
        };

        var leftIdentity = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _headerAvatarHost = new Border { Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center, Child = new AvatarControl("lead", 34) };
        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleTopRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _stageTitle = new TextBlock { Text = "总管", FontSize = 15.8, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, VerticalAlignment = VerticalAlignment.Center };
        titleTopRow.Children.Add(_stageTitle);
        titleTopRow.Children.Add(_sessionPickerBtn);
        _stageSubtitle = new TextBlock
        {
            Text = "正在唤醒星际伙伴基地…",
            FontSize = 11.4,
            Foreground = UiTheme.InkMuted,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1.5, 0, 0),
        };
        titleStack.Children.Add(titleTopRow);
        titleStack.Children.Add(_stageSubtitle);
        leftIdentity.Children.Add(_headerAvatarHost);
        leftIdentity.Children.Add(titleStack);
        topIdentityDock.Children.Add(leftIdentity);
        roomHeadStack.Children.Add(topIdentityDock);

        // Non-Blocking Live Background Voice Call Bar (allows chatting & working freely during voice calls!)
        _liveVoiceBar = new Border
        {
            Background = UiTheme.BrushHex("#102042"),
            BorderBrush = UiTheme.BrushHex("#2A5496"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 7, 12, 7),
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed,
        };
        var liveVoiceDock = new DockPanel { LastChildFill = true };
        var liveVoiceActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var expandVoiceBtn = UiTheme.CreatePillButton("展开语音窗", lagoon: true);
        expandVoiceBtn.Padding = new Thickness(10, 3, 10, 3);
        expandVoiceBtn.Margin = new Thickness(8, 0, 6, 0);
        expandVoiceBtn.Click += async (_, _) => await OpenVoiceStudioAsync();

        var quickHangupBtn = UiTheme.CreatePillButton("挂断");
        quickHangupBtn.Padding = new Thickness(10, 3, 10, 3);
        quickHangupBtn.Foreground = UiTheme.DangerText;
        quickHangupBtn.Background = UiTheme.DangerSoft;
        quickHangupBtn.BorderBrush = UiTheme.BrushHex("#882947");
        quickHangupBtn.Click += async (_, _) => await VoiceEngine.HangUpAsync();

        liveVoiceActions.Children.Add(expandVoiceBtn);
        liveVoiceActions.Children.Add(quickHangupBtn);
        DockPanel.SetDock(liveVoiceActions, Dock.Right);
        liveVoiceDock.Children.Add(liveVoiceActions);

        var liveBadge = UiTheme.CreateBadge("🎙 小伴实时通话中", UiTheme.LagoonSoft, UiTheme.Lagoon, UiTheme.BrushHex("#284D8A"));
        liveBadge.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(liveBadge, Dock.Left);
        liveVoiceDock.Children.Add(liveBadge);

        _liveVoiceText = new TextBlock
        {
            Text = "后台通话进行中 · 可自由切换会话、打字或处理其他工作",
            FontSize = 12,
            Foreground = UiTheme.InkPrimary,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        liveVoiceDock.Children.Add(_liveVoiceText);
        _liveVoiceBar.Child = liveVoiceDock;
        roomHeadStack.Children.Add(_liveVoiceBar);

        roomHeaderBorder.Child = roomHeadStack;
        Grid.SetRow(roomHeaderBorder, 1);
        stageGrid.Children.Add(roomHeaderBorder);

        // Messages Stream
        _messagesPanel = new StackPanel { MaxWidth = 860, Margin = new Thickness(20, 14, 20, 14) };
        _messagesScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _messagesPanel,
        };
        Grid.SetRow(_messagesScroll, 2);
        stageGrid.Children.Add(_messagesScroll);

        // 极简双层沉浸式输入框（去除多余的红色长条与底部悬浮孤儿条，释放大面积聊天视野）
        var composeOuter = new StackPanel { MaxWidth = 860, Margin = new Thickness(20, 0, 20, 10) };

        // 轻量化无边框跟进建议胶囊（仅在空闲且有对话时柔和出现）
        _inChatMagicBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6),
            Visibility = Visibility.Collapsed,
        };
        var magicPrompts = new[]
        {
            ("举个简单例子", "能用生活中的简单例子再解释一下刚才说的吗？"),
            ("用更简单的话讲", "请用更短、更简单好懂的大白话再讲一遍重点！"),
            ("接着往下展开", "很有意思！请接着刚才的思路继续往下展开吧。"),
        };
        foreach (var (mLabel, mFill) in magicPrompts)
        {
            var mBtn = UiTheme.CreatePillButton(mLabel, quiet: true);
            mBtn.FontSize = 11.2;
            mBtn.Foreground = UiTheme.InkSecondary;
            mBtn.Padding = new Thickness(10, 3, 10, 3);
            mBtn.Margin = new Thickness(3, 0, 3, 0);
            mBtn.Background = new SolidColorBrush(Color.FromArgb(105, 16, 23, 52));
            mBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 148, 168, 255));
            string cap = mFill;
            mBtn.Click += (_, _) =>
            {
                _promptInput.Text = cap;
                _promptInput.Focus();
                _promptInput.CaretIndex = _promptInput.Text.Length;
            };
            _inChatMagicBar.Children.Add(mBtn);
        }
        composeOuter.Children.Add(_inChatMagicBar);

        var composerCard = new Border
        {
            Background = SpatialGlass.IslandSurface(220, 194),
            BorderBrush = SpatialGlass.GlassRimBrush(76, 22),
            BorderThickness = new Thickness(1.1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(14, 10, 14, 9),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Opacity = 0.34, Color = Color.FromRgb(3, 6, 18) },
        };
        var compStack = new StackPanel();

        // Machine Mode Toolbar
        _machinePanel = new Border
        {
            Background = UiTheme.CardSoft,
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 8),
            Visibility = Visibility.Collapsed,
        };
        var machWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        _machineToolCombo = new ComboBox { Width = 135, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(8, 4, 8, 4) };
        _machineToolCombo.Items.Add(new ComboBoxItem { Content = "查看目录 (list)", Tag = "list" });
        _machineToolCombo.Items.Add(new ComboBoxItem { Content = "读取文本 (read)", Tag = "read" });
        _machineToolCombo.Items.Add(new ComboBoxItem { Content = "写入文本 (write)", Tag = "write" });
        _machineToolCombo.Items.Add(new ComboBoxItem { Content = "打开文件 (open)", Tag = "open" });
        _machineToolCombo.Items.Add(new ComboBoxItem { Content = "PowerShell 命令", Tag = "powershell" });
        _machineToolCombo.SelectedIndex = 0;
        _machineToolCombo.SelectionChanged += (_, _) => UpdateScopeUi();

        _machinePathInput = UiTheme.CreateInputBox();
        _machinePathInput.Width = 210;
        _machinePathInput.Text = ".";
        _machinePathInput.Margin = new Thickness(0, 0, 8, 0);

        _machineOverwriteCheck = new CheckBox
        {
            Content = "允许覆盖",
            Foreground = UiTheme.InkSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            Visibility = Visibility.Collapsed,
        };

        _workspaceBtn = UiTheme.CreatePillButton("选择工作目录");
        _workspaceBtn.Padding = new Thickness(10, 4, 10, 4);
        _workspaceBtn.Click += async (_, _) => await ChooseWorkspaceFolderAsync();

        machWrap.Children.Add(_machineToolCombo);
        machWrap.Children.Add(_machinePathInput);
        machWrap.Children.Add(_machineOverwriteCheck);
        machWrap.Children.Add(_workspaceBtn);
        _machinePanel.Child = machWrap;
        compStack.Children.Add(_machinePanel);

        // Mentions Bar (for Group Chat)
        _mentionsBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
        compStack.Children.Add(_mentionsBar);

        // Queued Messages Dock（对方回复期间可连续输入排队，支持撤回改字、单条移除与清空）
        _queueTitleText = new TextBlock
        {
            Text = "⏳ 待发队列",
            FontSize = 11.4,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.Lagoon,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var clearQueueBtn = UiTheme.CreatePillButton("清空", quiet: true);
        clearQueueBtn.Padding = new Thickness(8, 1.5, 8, 1.5);
        clearQueueBtn.FontSize = 11;
        clearQueueBtn.Foreground = UiTheme.InkMuted;
        clearQueueBtn.Click += (_, _) => ClearCurrentQueue();
        var queueHead = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        DockPanel.SetDock(clearQueueBtn, Dock.Right);
        queueHead.Children.Add(clearQueueBtn);
        queueHead.Children.Add(_queueTitleText);

        _queueItemsStack = new StackPanel();
        var queueScroll = new ScrollViewer
        {
            MaxHeight = 116,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _queueItemsStack,
        };
        var queueInner = new StackPanel();
        queueInner.Children.Add(queueHead);
        queueInner.Children.Add(queueScroll);
        _queueBar = new Border
        {
            Background = UiTheme.BrushHex("#D4121A3B"),
            BorderBrush = UiTheme.BrushHex("#364D92"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(11, 7, 10, 6),
            Margin = new Thickness(0, 0, 0, 8),
            Visibility = Visibility.Collapsed,
            Child = queueInner,
        };
        compStack.Children.Add(_queueBar);

        // Pending Attachments Preview Strip (Screenshots, Images, Documents)
        _attachmentsBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
        compStack.Children.Add(_attachmentsBar);

        // Live Voice Dictation Waveform Strip（点击「语音」或按 Ctrl+M 展开，实时 9 柱星海声浪 + 取消 / 转文字 / 转字并发送）
        _voicePulseDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = UiTheme.BrushHex("#FB7185"),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var waveRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Height = 20,
            Margin = new Thickness(0, 0, 10, 0),
        };
        _voiceWaveBars = new Rectangle[9];
        string[] waveColors = { "#38BDF8", "#60A5FA", "#818CF8", "#A78BFA", "#F472B6", "#A78BFA", "#818CF8", "#60A5FA", "#38BDF8" };
        for (int wi = 0; wi < _voiceWaveBars.Length; wi++)
        {
            var bar = new Rectangle
            {
                Width = 3,
                Height = 5,
                RadiusX = 1.5,
                RadiusY = 1.5,
                Fill = UiTheme.BrushHex(waveColors[wi]),
                Margin = new Thickness(1.2, 0, 1.2, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            _voiceWaveBars[wi] = bar;
            waveRow.Children.Add(bar);
        }
        _voiceStatusText = new TextBlock
        {
            Text = "正在聆听 · 00:00 · 说完点右侧转文字或按 Ctrl+M",
            FontSize = 12,
            Foreground = UiTheme.InkPrimary,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var voiceRightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _voiceCancelBtn = UiTheme.CreatePillButton("✕ 取消", quiet: true);
        _voiceCancelBtn.Padding = new Thickness(9, 3, 9, 3);
        _voiceCancelBtn.FontSize = 11.4;
        _voiceCancelBtn.Margin = new Thickness(6, 0, 4, 0);
        _voiceCancelBtn.Click += (_, _) => CancelVoiceInput();

        _voiceDoneBtn = UiTheme.CreatePillButton("✓ 转文字", lagoon: true);
        _voiceDoneBtn.Padding = new Thickness(10, 3, 10, 3);
        _voiceDoneBtn.FontSize = 11.4;
        _voiceDoneBtn.Margin = new Thickness(0, 0, 4, 0);
        _voiceDoneBtn.Click += async (_, _) => await StopAndTranscribeVoiceInputAsync(autoSend: false);

        _voiceSendBtn = UiTheme.CreatePillButton("⚡ 转字并发送", primary: true);
        _voiceSendBtn.Padding = new Thickness(10, 3, 10, 3);
        _voiceSendBtn.FontSize = 11.4;
        _voiceSendBtn.Click += async (_, _) => await StopAndTranscribeVoiceInputAsync(autoSend: true);

        voiceRightBtns.Children.Add(_voiceCancelBtn);
        voiceRightBtns.Children.Add(_voiceDoneBtn);
        voiceRightBtns.Children.Add(_voiceSendBtn);

        var voiceDock = new DockPanel();
        DockPanel.SetDock(voiceRightBtns, Dock.Right);
        voiceDock.Children.Add(voiceRightBtns);
        var voiceLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        voiceLeft.Children.Add(_voicePulseDot);
        voiceLeft.Children.Add(waveRow);
        voiceLeft.Children.Add(_voiceStatusText);
        voiceDock.Children.Add(voiceLeft);

        _voiceBar = new Border
        {
            Background = UiTheme.BrushHex("#D918153A"),
            BorderBrush = UiTheme.BrushHex("#7E3878"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(11, 6, 9, 6),
            Margin = new Thickness(0, 0, 0, 8),
            Visibility = Visibility.Collapsed,
            Child = voiceDock,
        };
        compStack.Children.Add(_voiceBar);

        // Prompt Input with Starlight Placeholder
        var inputGrid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        _promptInput = new TextBox
        {
            FontFamily = UiTheme.BodyFont,
            FontSize = 13.8,
            Foreground = UiTheme.InkPrimary,
            CaretBrush = UiTheme.Lagoon,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 40,
            MaxHeight = 150,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _promptPlaceholder = new TextBlock
        {
            Text = "给总管发消息…",
            FontSize = 13.8,
            Foreground = UiTheme.InkMuted,
            IsHitTestVisible = false,
            Margin = new Thickness(3, 2, 0, 0),
        };
        _promptInput.TextChanged += (_, _) =>
        {
            _promptPlaceholder.Visibility = string.IsNullOrEmpty(_promptInput.Text) ? Visibility.Visible : Visibility.Collapsed;
            RememberDraft();
            UpdateSendEnabled();
            RefreshPetMood();
        };
        _promptInput.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && CurrentView != "machine")
            {
                if (Clipboard.ContainsImage())
                {
                    e.Handled = true;
                    await AttachClipboardImageAsync();
                    return;
                }
                if (Clipboard.ContainsFileDropList())
                {
                    var dropped = Clipboard.GetFileDropList();
                    if (dropped.Count > 0)
                    {
                        e.Handled = true;
                        var paths = new List<string>();
                        foreach (string? p in dropped)
                        {
                            if (!string.IsNullOrWhiteSpace(p)) paths.Add(p);
                        }
                        await AttachFilesAsync(paths);
                        return;
                    }
                }
            }
            if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                bool manualMach = CurrentView == "machine";
                if (manualMach && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
                e.Handled = true;
                await SendCurrentAsync();
            }
        };
        inputGrid.Children.Add(_promptPlaceholder);
        inputGrid.Children.Add(_promptInput);
        compStack.Children.Add(inputGrid);

        // Composer Bottom Actions Row（内嵌「智能引擎」大脑切换器 + 无边框矢量工具芯片，消除四层堆叠）
        var compToolsDock = new DockPanel();
        var rightSendStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        _meterHandle = new Border
        {
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(Color.FromArgb(110, 18, 26, 58)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(56, 120, 142, 232)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 4.5, 9, 4.5),
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = "切换 AI 大脑模型、配置官方 API Key 或查看思考消耗",
            Child = UiTheme.CreateIconText("cpu", "大脑引擎 ▾", UiTheme.BrushHex("#A5B4FC"), UiTheme.InkSecondary, 12.5, 11.6),
        };
        _meterHandle.MouseEnter += (_, _) =>
        {
            _meterHandle.Background = UiTheme.CardHover;
            _meterHandle.BorderBrush = UiTheme.LineStrong;
        };
        _meterHandle.MouseLeave += (_, _) =>
        {
            _meterHandle.Background = new SolidColorBrush(Color.FromArgb(110, 18, 26, 58));
            _meterHandle.BorderBrush = new SolidColorBrush(Color.FromArgb(56, 120, 142, 232));
        };
        (_meterPopup, _meterCard, _meterUsageTabBtn, _meterModelTabBtn, _meterUsagePane, _meterModelPane) = BuildMeterPopup();
        _meterHandle.MouseLeftButtonUp += async (_, _) =>
        {
            if (_meterPopup.IsOpen) _meterPopup.IsOpen = false;
            else await OpenMeterHudAsync();
        };
        rightSendStack.Children.Add(_meterHandle);

        _stopRunBtn = UiTheme.CreatePillButton("");
        _stopRunBtn.Content = UiTheme.CreateIconText("stop", "停止", UiTheme.DangerText, UiTheme.DangerText, 10, 12, FontWeights.SemiBold);
        _stopRunBtn.Padding = new Thickness(11, 5.5, 11, 5.5);
        _stopRunBtn.Margin = new Thickness(0, 0, 6, 0);
        _stopRunBtn.Background = UiTheme.DangerSoft;
        _stopRunBtn.BorderBrush = UiTheme.BrushHex("#882947");
        _stopRunBtn.Foreground = UiTheme.DangerText;
        _stopRunBtn.Visibility = Visibility.Collapsed;
        _stopRunBtn.ToolTip = "立即停止当前电脑操控或工具任务";
        _stopRunBtn.Click += async (_, _) => await CancelCurrentRunAsync();
        rightSendStack.Children.Add(_stopRunBtn);

        _voiceInputBtn = UiTheme.CreatePillButton("");
        _voiceInputBtn.Content = UiTheme.CreateIconText("mic", "语音", UiTheme.Lagoon, UiTheme.InkPrimary, 12.8, 12.1, FontWeights.Medium);
        _voiceInputBtn.Padding = new Thickness(10, 5.5, 10, 5.5);
        _voiceInputBtn.Margin = new Thickness(0, 0, 6, 0);
        _voiceInputBtn.ToolTip = "语音输入转文字（点击开麦，再点结束；快捷键 Ctrl+M，录音时按 Esc 取消）";
        _voiceInputBtn.Click += async (_, _) => await ToggleVoiceInputAsync();
        rightSendStack.Children.Add(_voiceInputBtn);

        _sendBtn = UiTheme.CreatePillButton("", primary: true);
        _sendBtn.Content = UiTheme.CreateIconText("send", "发送", Brushes.White, Brushes.White, 12.5, 12.4, FontWeights.SemiBold);
        _sendBtn.Padding = new Thickness(14, 5.5, 14, 5.5);
        _sendBtn.IsEnabled = false;
        _sendBtn.Click += async (_, _) => await SendCurrentAsync();
        rightSendStack.Children.Add(_sendBtn);
        DockPanel.SetDock(rightSendStack, Dock.Right);
        compToolsDock.Children.Add(rightSendStack);

        var leftTools = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        _attachBtn = UiTheme.CreatePillButton("", quiet: true);
        _attachBtn.Content = UiTheme.CreateIconText("paperclip", "附件", UiTheme.InkSecondary, UiTheme.InkSecondary, 12.5, 12);
        _attachBtn.Padding = new Thickness(9, 4.5, 9, 4.5);
        _attachBtn.Margin = new Thickness(0, 0, 4, 0);
        _attachBtn.ToolTip = "添加图片、截图或文档（也支持直接 Ctrl+V 粘贴截图，或把文件拖进窗口）";
        _attachBtn.Click += async (_, _) => await PickAndAttachFilesAsync();

        _webSearchBtn = UiTheme.CreatePillButton("", quiet: true);
        _webSearchBtn.Content = UiTheme.CreateIconText("globe", "联网", UiTheme.InkSecondary, UiTheme.InkSecondary, 12.5, 12);
        _webSearchBtn.Padding = new Thickness(9, 4.5, 9, 4.5);
        _webSearchBtn.Margin = new Thickness(0, 0, 4, 0);
        _webSearchBtn.ToolTip = "开启后先联网查今天的最新资讯与资料再回答（离线模式下自动关闭）";
        _webSearchBtn.Click += (_, _) =>
        {
            if (_localModelCheck.IsChecked == true)
            {
                ShowNotice("当前处于断网离线模式，关闭「仅本地大脑」后即可开启联网搜索。", "warning");
                return;
            }
            _webSearchEnabled = !_webSearchEnabled;
            UpdateScopeUi();
        };

        _computerUseBtn = UiTheme.CreatePillButton("", quiet: true);
        _computerUseBtn.Content = UiTheme.CreateIconText("monitor", "电脑操控", UiTheme.InkSecondary, UiTheme.InkSecondary, 12.5, 12);
        _computerUseBtn.Padding = new Thickness(9, 4.5, 9, 4.5);
        _computerUseBtn.Margin = new Thickness(0, 0, 4, 0);
        _computerUseBtn.ToolTip = "开启内置 Agent 工具链与 Windows Computer Use：看屏幕、点鼠标、敲键盘、整理桌面与跑命令（写操作默认先弹窗征得你同意）";
        _computerUseBtn.Click += (_, _) =>
        {
            _computerUseEnabled = !_computerUseEnabled;
            UpdateScopeUi();
            ShowNotice(_computerUseEnabled
                ? "已开启「电脑操控」：当前伙伴可看屏幕、操作键鼠、读写文件与执行命令（敏感动作前会弹窗问你）。"
                : "已关闭「电脑操控」，恢复轻量对话模式。", "info");
        };

        _modeMenuBtn = UiTheme.CreatePillButton("", quiet: true);
        _modeMenuBtn.Content = UiTheme.CreateIconText("sparkles", "聊天方式 ▾", UiTheme.InkSecondary, UiTheme.InkSecondary, 12, 12);
        _modeMenuBtn.Padding = new Thickness(9, 4.5, 9, 4.5);
        _modeMenuBtn.Margin = new Thickness(0, 0, 4, 0);

        _modePopup = BuildModePopup();
        _modeMenuBtn.Click += (_, _) => _modePopup.IsOpen = !_modePopup.IsOpen;

        _dispatchRoleCombo = new ComboBox
        {
            Width = 122,
            Margin = new Thickness(0, 0, 4, 0),
            Padding = new Thickness(8, 3, 8, 3),
            Visibility = Visibility.Collapsed,
        };
        _dispatchRoleCombo.SelectionChanged += (_, _) =>
        {
            if (_dispatchRoleCombo.SelectedItem is ComboBoxItem { Tag: string rid }) _dispatchTargetRole = rid;
            UpdateScopeUi();
        };

        _accessMenuBtn = UiTheme.CreatePillButton("", quiet: true);
        _accessMenuBtn.Content = UiTheme.CreateIconText("shield", "权限 ▾", UiTheme.InkSecondary, UiTheme.InkSecondary, 12.5, 12);
        _accessMenuBtn.Padding = new Thickness(9, 4.5, 9, 4.5);
        (_accessPopup, _sessionLocalCheck, _localModelCheck, _cloudToolsCheck, _allowEditsCheck) = BuildAccessPopup();
        _accessMenuBtn.Click += (_, _) => _accessPopup.IsOpen = !_accessPopup.IsOpen;

        _contextRefBtn = UiTheme.CreatePillButton("@ 引用", quiet: true);
        _contextRefBtn.Padding = new Thickness(8, 4.5, 8, 4.5);
        _contextRefBtn.Margin = new Thickness(0, 0, 4, 0);
        _contextRefBtn.FontSize = 11.8;
        _contextRefBtn.Foreground = UiTheme.BrushHex("#A5B4FC");
        _contextRefBtn.ToolTip = "快捷插入 /技能SOP、@工作区文件 或 @kb:本地知识库 引用";
        _contextRefBtn.Click += async (_, _) => await OpenContextRefMenuAsync(_contextRefBtn);

        leftTools.Children.Add(_attachBtn);
        leftTools.Children.Add(_contextRefBtn);
        leftTools.Children.Add(_webSearchBtn);
        leftTools.Children.Add(_computerUseBtn);
        leftTools.Children.Add(_modeMenuBtn);
        leftTools.Children.Add(_dispatchRoleCombo);
        leftTools.Children.Add(_accessMenuBtn);
        compToolsDock.Children.Add(leftTools);
        compStack.Children.Add(compToolsDock);

        composerCard.Child = compStack;
        composeOuter.Children.Add(composerCard);

        var footDock = new DockPanel { Margin = new Thickness(4, 6, 4, 0) };
        var shortcutHint = new TextBlock
        {
            Text = "Enter 发送 · Shift+Enter 换行 · Ctrl+M 语音输入 · Ctrl+V 贴图",
            FontSize = 10.6,
            Foreground = UiTheme.InkMuted,
            Margin = new Thickness(12, 0, 0, 0),
        };
        DockPanel.SetDock(shortcutHint, Dock.Right);
        _scopeFootText = new TextBlock
        {
            Text = "本机电脑 · 星穹原生引擎",
            FontSize = 10.6,
            Foreground = UiTheme.InkMuted,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        footDock.Children.Add(shortcutHint);
        footDock.Children.Add(_scopeFootText);
        composeOuter.Children.Add(footDock);

        Grid.SetRow(composeOuter, 3);
        stageGrid.Children.Add(composeOuter);

        stageHost.Children.Add(stageGrid);

        // 悬浮星穹语义提示胶囊（Overlay 浮层，绝不顶乱排版、不把普通提示标成大红报错条，4.5 秒自动渐隐）
        _toastIconHost = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(7),
            Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _toastText = new TextBlock
        {
            FontFamily = UiTheme.BodyFont,
            FontSize = 12.2,
            Foreground = UiTheme.InkPrimary,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 460,
        };
        var toastCloseBtn = new TextBlock
        {
            Text = "×",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.InkSecondary,
            Cursor = Cursors.Hand,
            Padding = new Thickness(8, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "关闭提示",
        };
        toastCloseBtn.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            HideNoticeToast();
        };
        var toastDock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_toastIconHost, Dock.Left);
        DockPanel.SetDock(toastCloseBtn, Dock.Right);
        toastDock.Children.Add(_toastIconHost);
        toastDock.Children.Add(toastCloseBtn);
        toastDock.Children.Add(_toastText);

        _toastCard = new Border
        {
            Background = UiTheme.BrushHex("#F2102244"),
            BorderBrush = UiTheme.BrushHex("#3262A8"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 8, 12, 8),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(24, 96, 24, 0),
            Visibility = Visibility.Collapsed,
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Opacity = 0.62, Color = Color.FromRgb(2, 5, 16) },
            Child = toastDock,
        };
        Panel.SetZIndex(_toastCard, 90);
        stageHost.Children.Add(_toastCard);

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(4600) };
        _toastTimer.Tick += (_, _) => HideNoticeToast();

        // Luminous Spatial Glass Drag-and-Drop Overlay
        _dropOverlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(204, 10, 16, 38)),
            BorderBrush = UiTheme.Lagoon,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(20),
            Margin = new Thickness(14),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Child = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = "✨ 松手把图片或文档发给小伴",
                        FontSize = 20,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                    },
                    new TextBlock
                    {
                        Text = "支持 PNG / JPG / WebP 截图，以及 Word、Excel、PPT、PDF、代码与文本文件",
                        FontSize = 12.8,
                        Foreground = UiTheme.InkSecondary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 8, 0, 0),
                    },
                },
            },
        };
        stageHost.Children.Add(_dropOverlay);

        AllowDrop = true;
        PreviewDragEnter += (_, e) =>
        {
            if (CurrentView != "machine" && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dropOverlay.Visibility = Visibility.Visible;
                e.Handled = true;
            }
        };
        PreviewDragOver += (_, e) =>
        {
            if (CurrentView != "machine" && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dropOverlay.Visibility = Visibility.Visible;
                e.Handled = true;
            }
        };
        PreviewDragLeave += (_, _) => _dropOverlay.Visibility = Visibility.Collapsed;
        Drop += async (_, e) =>
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (CurrentView == "machine" || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                e.Handled = true;
                await AttachFilesAsync(files);
            }
        };

        Grid.SetColumn(stageHost, 2);
        rootGrid.Children.Add(stageHost);

        // =====================================================================
        // COLUMN 3: Floating Spatial Glass Slide-In Right Drawer
        // =====================================================================
        _rightDrawer = new Border
        {
            Background = SpatialGlass.IslandSurface(216, 190),
            BorderBrush = SpatialGlass.GlassRimBrush(62, 16),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Margin = new Thickness(0, 10, 10, 10),
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Opacity = 0.42, Color = Color.FromRgb(3, 6, 18) },
            Visibility = Visibility.Collapsed,
        };
        var drawerDock = new DockPanel { Margin = new Thickness(16, 12, 16, 14) };
        var drawerHead = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var closeDrawerBtn = UiTheme.CreatePillButton("×", quiet: true);
        closeDrawerBtn.Padding = new Thickness(8, 2, 8, 2);
        closeDrawerBtn.Click += (_, _) => SetDrawer("");
        DockPanel.SetDock(closeDrawerBtn, Dock.Right);
        _drawerTitle = new TextBlock { Text = "会话详情", FontSize = 15.5, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, VerticalAlignment = VerticalAlignment.Center };
        drawerHead.Children.Add(closeDrawerBtn);
        drawerHead.Children.Add(_drawerTitle);
        DockPanel.SetDock(drawerHead, Dock.Top);
        drawerDock.Children.Add(drawerHead);

        _drawerTabsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        _drawerMembersTab = UiTheme.CreatePillButton("成员阵容", primary: true);
        _drawerMembersTab.Margin = new Thickness(0, 0, 6, 0);
        _drawerMembersTab.Click += (_, _) => { _drawerShowResult = false; RenderDrawer(); };
        _drawerResultTab = UiTheme.CreatePillButton("交付成稿");
        _drawerResultTab.Click += (_, _) => { _drawerShowResult = true; RenderDrawer(); };
        _drawerTabsRow.Children.Add(_drawerMembersTab);
        _drawerTabsRow.Children.Add(_drawerResultTab);
        DockPanel.SetDock(_drawerTabsRow, Dock.Top);
        drawerDock.Children.Add(_drawerTabsRow);

        _drawerContent = new StackPanel();
        _drawerScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _drawerContent };
        drawerDock.Children.Add(_drawerScroll);
        _rightDrawer.Child = drawerDock;
        Grid.SetColumn(_rightDrawer, 3);
        rootGrid.Children.Add(_rightDrawer);

        outerHost.Children.Add(rootGrid);
        outerFrame.Child = outerHost;
        Content = outerFrame;

        VoiceEngine.PhaseChanged += (phase, msg) => Dispatcher.Invoke(() =>
        {
            RefreshPetMood();
            UpdateLiveVoiceBar(VoiceEngine.IsCallActive, string.IsNullOrWhiteSpace(msg) ? "后台通话进行中 · 可自由切换聊天与工作" : msg);
        });
        VoiceEngine.TranscriptLine += (speaker, text) => Dispatcher.Invoke(() =>
        {
            if (VoiceEngine.IsCallActive && !string.IsNullOrWhiteSpace(text))
            {
                UpdateLiveVoiceBar(true, $"{speaker}：{text.Trim()}");
            }
        });
        VoiceEngine.CallEnded += _ => Dispatcher.Invoke(async () =>
        {
            RefreshPetMood();
            UpdateLiveVoiceBar(false, "");
            await PersistLastVoiceSummaryAsync();
        });

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
        _pollTimer.Tick += async (_, _) => await PollLiveUpdatesAsync();

        _typewriterTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(25),
        };
        _typewriterTimer.Tick += (_, _) => OnTypewriterTick();

        _searchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
        _searchDebounceTimer.Tick += async (_, _) =>
        {
            _searchDebounceTimer.Stop();
            await RunGlobalHistorySearchAsync(_searchBox.Text.Trim());
        };

        _micRecorder.LevelChanged += lvl => Dispatcher.BeginInvoke(() => UpdateVoiceWaveform(lvl));
        _micRecorder.ElapsedChanged += sec => Dispatcher.BeginInvoke(() =>
        {
            if (!_micRecorder.IsRecording || _voiceTranscribing) return;
            var ts = TimeSpan.FromSeconds(sec);
            _voiceStatusText.Text = $"正在聆听 · {ts:mm\\:ss} · 说完点右侧转文字或按 Ctrl+M（Esc 取消）";
            _voicePulseDot.Opacity = ((int)(sec * 2.5) % 2 == 0) ? 1.0 : 0.35;
        });
        _micRecorder.MaxDurationReached += () => Dispatcher.BeginInvoke(async () =>
        {
            if (_micRecorder.IsRecording && !_voiceTranscribing)
            {
                ShowNotice("已达单段 60 秒语音上限，正在自动转文字…", "info");
                await StopAndTranscribeVoiceInputAsync(autoSend: false);
            }
        });

        SourceInitialized += (_, _) => TrayService.Attach();
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                ToggleStarryHub();
            }
            else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                await ToggleVoiceInputAsync();
            }
            else if (e.Key == Key.Escape && _micRecorder.IsRecording)
            {
                e.Handled = true;
                CancelVoiceInput();
            }
        };
        Loaded += async (_, _) =>
        {
            await InitializeWorkbenchAsync();
            _pollTimer.Start();
        };
        Closing += (_, e) =>
        {
            if (!_isAutoTest && !TrayService.AllowRealClose && TrayService.MinimizeToTray)
            {
                e.Cancel = true;
                Hide();
                TrayService.ShowFirstHideBalloonIfNeeded();
            }
        };
        Closed += (_, _) =>
        {
            _pollTimer.Stop();
            _typewriterTimer.Stop();
            _searchDebounceTimer.Stop();
            _micRecorder.Dispose();
            TrayService.Dispose();
            try { VoiceWindow?.Close(); } catch { }
            try { Pet.Close(); } catch { }
            VoiceEngine.Dispose();
        };
    }

    public void ForceRealExit()
    {
        TrayService.AllowRealClose = true;
        Close();
    }

    private void BringToFrontAndFocus(bool preferCompact)
    {
        if (ShellMode == "pet") SetShellMode(preferCompact ? "compact" : "main");
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        // 经典前置激活技巧，确保全局快捷键从任意窗口稳定唤回焦点
        bool prevTop = Topmost;
        Topmost = true;
        Activate();
        Topmost = prevTop || ShellMode == "compact";
        _promptInput.Focus();
    }

    private Button CreateRailButton(string icon, string tooltip, Action onClick)
    {
        var btn = new Button
        {
            ToolTip = tooltip,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 0, 8),
            Height = 44,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "b";
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        var stack = new FrameworkElementFactory(typeof(StackPanel));
        stack.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var ico = new FrameworkElementFactory(typeof(TextBlock));
        ico.SetValue(TextBlock.TextProperty, icon);
        ico.SetValue(TextBlock.FontSizeProperty, 16.0);
        ico.SetValue(TextBlock.ForegroundProperty, UiTheme.InkSecondary);
        ico.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        var lbl = new FrameworkElementFactory(typeof(TextBlock));
        lbl.SetValue(TextBlock.TextProperty, tooltip[..Math.Min(2, tooltip.Length)]);
        lbl.SetValue(TextBlock.FontSizeProperty, 10.0);
        lbl.SetValue(TextBlock.ForegroundProperty, UiTheme.InkMuted);
        lbl.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        stack.AppendChild(ico);
        stack.AppendChild(lbl);
        bd.AppendChild(stack);
        tpl.VisualTree = bd;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.PineActive, "b"));
        tpl.Triggers.Add(hover);
        btn.Template = tpl;
        btn.Click += (_, _) => onClick();
        UiMotion.AttachSpring(btn, 1.06, 0.93);
        return btn;
    }

    private static Button CreateCaptionButton(string glyph, bool isClose, Action onClick)
    {
        var btn = new Button
        {
            Content = glyph,
            Width = 36,
            Height = 26,
            FontSize = 12,
            Foreground = UiTheme.InkSecondary,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
        };
        WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.Name = "c";
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;

        var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hov.Setters.Add(new Setter(Border.BackgroundProperty, isClose ? UiTheme.BrushHex("#BE123C") : UiTheme.CardHover, "c"));
        if (isClose) hov.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
        tpl.Triggers.Add(hov);
        btn.Template = tpl;
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private Border BuildStarryHubCard(Action closeAction)
    {
        var cardBg = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(248, 12, 18, 42), 0.0),
                new GradientStop(Color.FromArgb(248, 18, 26, 58), 0.55),
                new GradientStop(Color.FromArgb(248, 23, 31, 70), 1.0),
            },
        };
        cardBg.Freeze();

        var rimBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0.25, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(196, 134, 152, 255), 0.0),
                new GradientStop(Color.FromArgb(128, 72, 94, 174), 0.55),
                new GradientStop(Color.FromArgb(95, 52, 70, 140), 1.0),
            },
        };
        rimBrush.Freeze();

        var card = new Border
        {
            Width = 364,
            Margin = new Thickness(12),
            Background = cardBg,
            BorderBrush = rimBrush,
            BorderThickness = new Thickness(1.1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(12),
            Effect = new DropShadowEffect
            {
                BlurRadius = 26,
                ShadowDepth = 8,
                Direction = 270,
                Opacity = 0.72,
                Color = Color.FromRgb(2, 4, 14),
            },
        };

        var root = new StackPanel();

        // 1. 顶部星穹中枢标题头
        var headDock = new DockPanel { Margin = new Thickness(2, 0, 2, 10) };
        var headCrest = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(9),
            Background = UiTheme.NebulaGradient,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = UiTheme.CreateVectorIcon("sparkles", Brushes.White, 15),
        };
        DockPanel.SetDock(headCrest, Dock.Left);
        headDock.Children.Add(headCrest);

        var keycap = new Border
        {
            Background = UiTheme.BrushHex("#0B1228"),
            BorderBrush = UiTheme.BrushHex("#2E4A84"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2.5, 7, 2.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "Ctrl+K",
                FontFamily = UiTheme.MonoFont,
                FontSize = 10.4,
                Foreground = UiTheme.BrushHex("#BAE6FD"),
            },
        };
        DockPanel.SetDock(keycap, Dock.Right);
        headDock.Children.Add(keycap);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "星穹控制中枢",
            FontSize = 13.8,
            FontWeight = FontWeights.Bold,
            Foreground = UiTheme.InkPrimary,
        });
        _hubStatusText = new TextBlock
        {
            Text = $"{Math.Max(_roles.Count, 8)} 位伙伴在线 · 随时待命",
            FontSize = 10.8,
            Foreground = UiTheme.InkSecondary,
            Margin = new Thickness(0, 1, 0, 0),
        };
        titleStack.Children.Add(_hubStatusText);
        headDock.Children.Add(titleStack);
        root.Children.Add(headDock);

        // 2. 2×3 空间玻璃快捷指令磁贴
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };

        Border MakeTile(string iconKey, Brush tileBg, Brush iconBrush, string title, string sub, Action onTap, out TextBlock subTb)
        {
            var iconBox = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(8),
                Background = tileBg,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = UiTheme.CreateVectorIcon(iconKey, iconBrush, 13),
            };
            var txtStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txtStack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.InkPrimary,
            });
            subTb = new TextBlock
            {
                Text = sub,
                FontSize = 10.4,
                Foreground = UiTheme.InkMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1.5, 0, 0),
            };
            txtStack.Children.Add(subTb);

            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(iconBox, Dock.Left);
            dock.Children.Add(iconBox);
            dock.Children.Add(txtStack);

            var tile = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(128, 13, 20, 48)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(60, 118, 140, 232)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 8, 9, 8),
                Margin = new Thickness(3),
                Cursor = Cursors.Hand,
                Child = dock,
            };
            tile.MouseEnter += (_, _) =>
            {
                tile.Background = UiTheme.BrushHex("#1F2C5D");
                tile.BorderBrush = UiTheme.BrushHex("#4E66C2");
            };
            tile.MouseLeave += (_, _) =>
            {
                bool activeCu = ReferenceEquals(tile, _hubCuTile) && _computerUseEnabled;
                tile.Background = activeCu ? UiTheme.BrushHex("#241F5C") : new SolidColorBrush(Color.FromArgb(128, 13, 20, 48));
                tile.BorderBrush = activeCu ? UiTheme.BrushHex("#7B6BFF") : new SolidColorBrush(Color.FromArgb(60, 118, 140, 232));
            };
            tile.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                onTap();
            };
            return tile;
        }

        grid.Children.Add(MakeTile(
            "plus", UiTheme.BrushHex("#132B52"), UiTheme.Lagoon,
            "开启新话题", "清空上下文另起新篇",
            async () =>
            {
                closeAction();
                await ChangeSessionAsync("new");
                _promptInput.Focus();
            }, out _));

        grid.Children.Add(MakeTile(
            "cpu", UiTheme.BrushHex("#221E54"), UiTheme.BrushHex("#C4B5FD"),
            "配置官方 API", "选厂商填 Key 即用",
            () =>
            {
                closeAction();
                OpenRoleEditor(createNew: false, preferApiMode: true);
            }, out _));

        grid.Children.Add(MakeTile(
            "sparkles", UiTheme.BrushHex("#13294E"), UiTheme.BrushHex("#7DD3FC"),
            "悬浮快问小窗", "置顶迷你窗随时发问",
            () =>
            {
                closeAction();
                SetShellMode("compact");
            }, out _));

        grid.Children.Add(MakeTile(
            "planet", UiTheme.BrushHex("#1A2654"), UiTheme.BrushHex("#93C5FD"),
            "变身桌面小宠", "3D 悬浮伴侣摸头互动",
            () =>
            {
                closeAction();
                SetShellMode("pet");
            }, out _));

        _hubCuTile = MakeTile(
            "monitor", UiTheme.BrushHex("#231D52"), UiTheme.BrushHex("#A5B4FC"),
            "电脑操控开关", _computerUseEnabled ? "已开启 · 点击关闭" : "未开启 · 点击解锁",
            () =>
            {
                _computerUseEnabled = !_computerUseEnabled;
                UpdateScopeUi();
                RefreshStarryHubState();
                ShowNotice(_computerUseEnabled
                    ? "已开启「电脑操控」：当前伙伴可看屏幕、操作键鼠、读写文件与执行命令（敏感动作前会弹窗问你）。"
                    : "已关闭「电脑操控」，恢复轻量对话模式。", "info");
            }, out _hubCuSubText);
        grid.Children.Add(_hubCuTile);

        string wsLeaf = string.IsNullOrEmpty(_workspacePath) ? "默认工作目录" : System.IO.Path.GetFileName(_workspacePath.TrimEnd('\\', '/'));
        grid.Children.Add(MakeTile(
            "layers", UiTheme.BrushHex("#18254D"), UiTheme.BrushHex("#A5B4FC"),
            "工作文件夹", wsLeaf,
            async () =>
            {
                closeAction();
                await ChooseWorkspaceFolderAsync();
            }, out _hubWsSubText));

        root.Children.Add(grid);

        // 3. 柔和渐隐分割线
        var divGrad = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, 62, 83, 156), 0.0),
                new GradientStop(Color.FromArgb(170, 62, 83, 156), 0.2),
                new GradientStop(Color.FromArgb(170, 62, 83, 156), 0.8),
                new GradientStop(Color.FromArgb(0, 62, 83, 156), 1.0),
            },
        };
        divGrad.Freeze();
        root.Children.Add(new Border { Height = 1, Margin = new Thickness(6, 9, 6, 8), Background = divGrad });

        // 4. 底部三合一常驻入口（语音电话 / 记忆本 / 星海光速跃迁小彩蛋）
        var footGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };

        Button MakeFootBtn(string iconKey, string label, Brush accent, Action onTap)
        {
            var b = UiTheme.CreatePillButton("", quiet: true);
            b.Content = UiTheme.CreateIconText(iconKey, label, accent, UiTheme.InkSecondary, 12, 11.4);
            b.Padding = new Thickness(6, 5.5, 6, 5.5);
            b.Margin = new Thickness(2, 0, 2, 0);
            b.Click += (_, _) => onTap();
            return b;
        }

        footGrid.Children.Add(MakeFootBtn("phone", "打电话", UiTheme.Lagoon, async () =>
        {
            closeAction();
            await OpenVoiceStudioAsync();
        }));
        footGrid.Children.Add(MakeFootBtn("layers", "记忆本", UiTheme.BrushHex("#C4B5FD"), () =>
        {
            closeAction();
            OpenMemoryBook();
        }));
        footGrid.Children.Add(MakeFootBtn("sparkles", "星海跃迁", UiTheme.BrushHex("#7DD3FC"), () =>
        {
            closeAction();
            _starfield.TriggerWarp(1.0);
            ShowNotice("✦ 星海跃迁引擎全速启动！愿今天每一次探索都闪闪发光。", "success");
        }));

        root.Children.Add(footGrid);
        card.Child = root;
        return card;
    }

    private void RefreshStarryHubState()
    {
        if (_hubStatusText != null)
        {
            string cuTag = _computerUseEnabled ? "电脑操控已开启" : "轻量伴侣待命";
            _hubStatusText.Text = $"{Math.Max(_roles.Count, 8)} 位伙伴在线 · {cuTag}";
        }
        if (_hubCuSubText != null)
        {
            _hubCuSubText.Text = _computerUseEnabled ? "已开启 · 点击关闭" : "未开启 · 点击解锁";
            _hubCuSubText.Foreground = _computerUseEnabled ? UiTheme.BrushHex("#C4B5FD") : UiTheme.InkMuted;
        }
        if (_hubCuTile != null)
        {
            _hubCuTile.Background = _computerUseEnabled
                ? UiTheme.BrushHex("#241F5C")
                : new SolidColorBrush(Color.FromArgb(128, 13, 20, 48));
            _hubCuTile.BorderBrush = _computerUseEnabled
                ? UiTheme.BrushHex("#7B6BFF")
                : new SolidColorBrush(Color.FromArgb(60, 118, 140, 232));
        }
        if (_hubWsSubText != null)
        {
            _hubWsSubText.Text = string.IsNullOrEmpty(_workspacePath)
                ? "默认工作目录"
                : System.IO.Path.GetFileName(_workspacePath.TrimEnd('\\', '/'));
        }
    }

    private void ToggleStarryHub()
    {
        if (_starryHubPopup == null)
        {
            _starryHubPopup = new Popup
            {
                PlacementTarget = _brandCrest,
                Placement = PlacementMode.Right,
                HorizontalOffset = 8,
                VerticalOffset = -4,
                StaysOpen = false,
                AllowsTransparency = true,
            };
            _starryHubCard = BuildStarryHubCard(() =>
            {
                if (_starryHubPopup != null) _starryHubPopup.IsOpen = false;
            });
            _starryHubPopup.Child = _starryHubCard;
        }

        if (_starryHubPopup.IsOpen)
        {
            _starryHubPopup.IsOpen = false;
            return;
        }

        RefreshStarryHubState();
        _starfield.TriggerWarp(0.28);
        _starryHubPopup.IsOpen = true;
        if (_starryHubCard != null) UiMotion.PopOpen(_starryHubCard);
    }

    public void OpenStarryHubForTest() => ToggleStarryHub();

    public Window CreateStarryHubPreviewForTest()
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FontFamily = UiTheme.BodyFont,
        };
        w.Content = BuildStarryHubCard(() => w.Close());
        RefreshStarryHubState();
        return w;
    }

    private Popup BuildModePopup()
    {
        var pop = new Popup
        {
            PlacementTarget = _modeMenuBtn,
            Placement = PlacementMode.Top,
            StaysOpen = false,
            AllowsTransparency = true,
            VerticalOffset = -6,
        };
        var card = new Border
        {
            Background = UiTheme.CardWhite,
            BorderBrush = UiTheme.LineStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(8),
            Width = 276,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
        };
        var st = new StackPanel();
        Border AddModeOpt(string m, string title, string sub)
        {
            var b = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7, 10, 7),
                Cursor = Cursors.Hand,
            };
            b.MouseEnter += (_, _) => b.Background = UiTheme.CardHover;
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.InkPrimary });
            sp.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = UiTheme.InkSecondary, TextWrapping = TextWrapping.Wrap });
            b.Child = sp;
            b.MouseLeftButtonUp += (_, _) =>
            {
                ActiveMode = m;
                pop.IsOpen = false;
                UpdateScopeUi();
            };
            st.Children.Add(b);
            return b;
        }
        AddModeOpt("chat", "💬 自由聊天（推荐）", "自然对话，主脑按需自动派发 dsv4.1 并发子代理");
        AddModeOpt("fanout", "⚡ 高并发子代理（dsv4.1 池）", "主脑拆成多路并行子任务 → dsv4.1 并发执行 → 主脑汇总");
        var dispatchOpt = AddModeOpt("dispatch", "🎯 找某一位伙伴", "直接让指定的小伙伴专门帮你处理");
        var swarmOpt = AddModeOpt("swarm", "🚀 全队大合作", "大家一起查资料、写稿子、检查，最后汇总成品");
        card.Child = st;
        pop.Child = card;
        pop.Opened += (_, _) =>
        {
            bool isLead = CurrentView == "role:lead";
            dispatchOpt.Visibility = isLead ? Visibility.Visible : Visibility.Collapsed;
            swarmOpt.Visibility = isLead ? Visibility.Visible : Visibility.Collapsed;
            UiMotion.PopOpen(card);
        };
        return pop;
    }

    private (Popup, CheckBox, CheckBox, CheckBox, CheckBox) BuildAccessPopup()
    {
        var pop = new Popup
        {
            PlacementTarget = _accessMenuBtn,
            Placement = PlacementMode.Top,
            StaysOpen = false,
            AllowsTransparency = true,
            VerticalOffset = -6,
        };
        var card = new Border
        {
            Background = UiTheme.CardWhite,
            BorderBrush = UiTheme.LineStrong,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 12, 14, 12),
            Width = 285,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
        };
        var st = new StackPanel();

        var sessionLocal = new CheckBox
        {
            Content = "🔒 只留在自己电脑上（不同步到云端）",
            Foreground = UiTheme.InkPrimary,
            Margin = new Thickness(0, 0, 0, 8),
        };
        sessionLocal.Click += async (_, _) => await ToggleSessionLocalOnlyAsync(sessionLocal.IsChecked == true);

        var localModel = new CheckBox
        {
            Content = "💻 断网也能用（只用本机离线大脑）",
            Foreground = UiTheme.InkPrimary,
            Margin = new Thickness(0, 0, 0, 8),
        };
        localModel.Click += (_, _) => UpdateScopeUi();

        var cloudTools = new CheckBox
        {
            Content = "📂 允许小伙伴查看我选的文件夹",
            Foreground = UiTheme.InkPrimary,
            Margin = new Thickness(0, 0, 0, 8),
        };
        cloudTools.Click += (_, _) => UpdateScopeUi();

        var allowEdits = new CheckBox
        {
            Content = "✏️ 允许帮我改文件或运行工具（每次先问我）",
            Foreground = UiTheme.InkPrimary,
            Margin = new Thickness(0, 0, 0, 10),
        };
        allowEdits.Click += (_, _) => UpdateScopeUi();

        var chooseDirBtn = UiTheme.CreatePillButton("切换本机工作目录…");
        chooseDirBtn.Margin = new Thickness(0, 0, 0, 6);
        chooseDirBtn.Click += async (_, _) =>
        {
            pop.IsOpen = false;
            await ChooseWorkspaceFolderAsync();
        };

        var policyBtn = UiTheme.CreatePillButton("🛡️ 分级权限白名单与审计日志…", lagoon: true);
        policyBtn.Click += (_, _) =>
        {
            pop.IsOpen = false;
            OpenSafetyCenter("perm");
        };

        st.Children.Add(sessionLocal);
        st.Children.Add(localModel);
        st.Children.Add(cloudTools);
        st.Children.Add(allowEdits);
        st.Children.Add(chooseDirBtn);
        st.Children.Add(policyBtn);
        card.Child = st;
        pop.Child = card;
        pop.Opened += (_, _) => UiMotion.PopOpen(card);
        return (pop, sessionLocal, localModel, cloudTools, allowEdits);
    }

    private (Popup, Border, Button, Button, StackPanel, StackPanel) BuildMeterPopup()
    {
        var pop = new Popup
        {
            PlacementTarget = _meterHandle,
            Placement = PlacementMode.Top,
            StaysOpen = false,
            AllowsTransparency = true,
            VerticalOffset = -8,
            HorizontalOffset = -150,
        };
        var card = new Border
        {
            Background = UiTheme.MakeLinear("#141C3C", "#19234B", 90),
            BorderBrush = UiTheme.BrushHex("#4E5BA6"),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16, 12, 16, 14),
            Width = 380,
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.55, Color = Colors.Black },
        };
        var st = new StackPanel();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var usageBtn = UiTheme.CreatePillButton("本轮用量", primary: true);
        usageBtn.Margin = new Thickness(0, 0, 8, 0);
        var modelBtn = UiTheme.CreatePillButton("模型与思考");

        var usagePane = new StackPanel();
        var modelPane = new StackPanel { Visibility = Visibility.Collapsed };

        usageBtn.Click += (_, _) =>
        {
            _meterShowModel = false;
            usagePane.Visibility = Visibility.Visible;
            modelPane.Visibility = Visibility.Collapsed;
        };
        modelBtn.Click += async (_, _) =>
        {
            _meterShowModel = true;
            usagePane.Visibility = Visibility.Collapsed;
            modelPane.Visibility = Visibility.Visible;
            await PopulateMeterModelPaneAsync();
        };

        tabs.Children.Add(usageBtn);
        tabs.Children.Add(modelBtn);
        st.Children.Add(tabs);
        st.Children.Add(usagePane);
        st.Children.Add(modelPane);
        card.Child = st;
        pop.Child = card;
        pop.Opened += (_, _) => UiMotion.PopOpen(card);
        return (pop, card, usageBtn, modelBtn, usagePane, modelPane);
    }

    // =====================================================================
    // Three-Mode Native Window Switching (Main / Compact / Pet)
    // =====================================================================
    public void SetShellMode(string nextMode)
    {
        if (nextMode == ShellMode) return;
        if (ShellMode == "main" && WindowState == WindowState.Normal)
        {
            _savedMainBounds = new Rect(Left, Top, Width, Height);
        }

        ShellMode = nextMode;
        if (nextMode == "pet")
        {
            RefreshPetMood();
            Pet.Show();
            Pet.Activate();
            Hide();
            return;
        }

        Pet.Hide();
        if (!IsVisible) Show();
        Activate();

        if (nextMode == "compact")
        {
            WindowState = WindowState.Normal;
            Topmost = true;
            MinWidth = 380;
            MinHeight = 500;
            Width = 432;
            Height = 630;
            var area = SystemParameters.WorkArea;
            Left = Math.Max(20, area.Right - Width - 28);
            Top = Math.Max(20, area.Bottom - Height - 36);

            _railCol.Width = new GridLength(0);
            _sidebarCol.Width = new GridLength(0);
            SetDrawer("");
            _stageRightActions.Visibility = Visibility.Collapsed;
            _compactTopBar.Visibility = Visibility.Visible;
            _compactTitle.Text = $"✦ {_stageTitle.Text}";
        }
        else // "main"
        {
            Topmost = false;
            MinWidth = 860;
            MinHeight = 600;
            Left = _savedMainBounds.Left;
            Top = _savedMainBounds.Top;
            Width = _savedMainBounds.Width;
            Height = _savedMainBounds.Height;

            _railCol.Width = new GridLength(76);
            _sidebarCol.Width = new GridLength(288);
            _stageRightActions.Visibility = Visibility.Visible;
            _compactTopBar.Visibility = Visibility.Collapsed;
        }
        _promptInput.Focus();
    }

    private void RefreshPetMood()
    {
        bool awaitingApproval = _currentRun?["approval"] is JsonObject
            || _activeRuns.Any(a => a?["awaiting_approval"]?.GetValue<bool>() == true);
        int runningCount = _activeRuns.Count;
        bool hasDraft = !string.IsNullOrWhiteSpace(_promptInput.Text);
        Pet.UpdateState(VoiceEngine.IsCallActive, awaitingApproval, runningCount, hasDraft);
    }

    // =====================================================================
    // Backend Initialization & Live Synchronization
    // =====================================================================
    private async Task InitializeWorkbenchAsync()
    {
        try
        {
            var settings = await Engine.GetAsync("/api/settings");
            _roles = settings["roles"]?.AsArray() ?? new JsonArray();
            _providers = settings["providers"]?.AsObject() ?? new JsonObject();
            _apiPresets = settings["api_presets"]?.AsArray() ?? new JsonArray();
            _workspacePath = settings["workspace"]?.GetValue<string>() ?? "";
            _hostState = settings["host_state"]?.AsObject() ?? new JsonObject();
            _subagentConfig = settings["subagent"]?.AsObject() ?? new JsonObject();

            PopulateDispatchRoleCombo();
            await RefreshSidebarAsync();
            await OpenConversationAsync("role:lead");
        }
        catch (Exception ex)
        {
            ShowNotice("初始化失败：" + ex.Message);
        }
    }

    private void PopulateDispatchRoleCombo()
    {
        _dispatchRoleCombo.Items.Clear();
        foreach (var item in _roles)
        {
            if (item is not JsonObject r) continue;
            string rid = r["id"]?.GetValue<string>() ?? "";
            if (rid == "lead") continue;
            string name = r["name"]?.GetValue<string>() ?? rid;
            var opt = new ComboBoxItem { Content = $"派给 {name}", Tag = rid };
            _dispatchRoleCombo.Items.Add(opt);
            if (rid == _dispatchTargetRole) _dispatchRoleCombo.SelectedItem = opt;
        }
        if (_dispatchRoleCombo.SelectedItem == null && _dispatchRoleCombo.Items.Count > 0)
            _dispatchRoleCombo.SelectedIndex = 0;
    }

    public async Task RefreshSidebarAsync()
    {
        var recent = await Engine.GetAsync("/api/runs");
        _groups = recent["groups"]?.AsArray() ?? new JsonArray();
        _recentRuns = recent["runs"]?.AsArray() ?? new JsonArray();
        _activeRuns = recent["active"]?.AsArray() ?? new JsonArray();
        if (recent["host_state"] is JsonObject hs) _hostState = hs;
        if (recent["automation_notifications"] is JsonArray autoNotifs && autoNotifs.Count > 0)
        {
            var lastN = autoNotifs.OfType<JsonObject>().LastOrDefault();
            if (lastN != null)
            {
                string jName = lastN["name"]?.GetValue<string>() ?? "定时任务";
                string jSum = lastN["summary"]?.GetValue<string>() ?? "已完成";
                ShowNotice($"⏰ 后台自动化「{jName}」已执行完成：{jSum}", "info");
            }
        }

        UpdateLiveConnectionFooter();
        UpdateInboxBadge();
        RenderContacts();
        RenderRecentSessions();
        RefreshPetMood();
    }

    private void UpdateLiveConnectionFooter()
    {
        bool relayConnected = _hostState["relay_connected"]?.GetValue<bool>() ?? false;
        bool relayEnabled = _hostState["relay_enabled"]?.GetValue<bool>() ?? false;
        if (relayConnected)
        {
            _liveStatusDot.Fill = UiTheme.Lagoon;
            _liveStatusText.Text = "星穹在线 · 关机接力实时同步";
        }
        else if (relayEnabled)
        {
            _liveStatusDot.Fill = UiTheme.AmberText;
            _liveStatusText.Text = "星穹在线 · 正在连接接力服务器";
        }
        else
        {
            _liveStatusDot.Fill = UiTheme.BrushHex("#818CF8");
            _liveStatusText.Text = "星穹工作台在线 · 本机主力就绪";
        }
    }

    private void UpdateInboxBadge()
    {
        int n = _activeRuns.Count;
        _inboxCountText.Text = n.ToString();
        _inboxBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public async Task OpenConversationAsync(string roomOrView, string? sessionId = null)
    {
        int gen = ++_openConversationGen;
        try
        {
            RememberDraft();
            CurrentView = roomOrView;
            ShowNotice("");

            var loadedRuns = new List<JsonObject>();
            if (roomOrView == "machine")
            {
                ActiveMode = "machine";
                var recent = await Engine.GetAsync("/api/runs");
                if (gen != _openConversationGen) return;
                var machRuns = (recent["runs"]?.AsArray() ?? new JsonArray())
                    .OfType<JsonObject>()
                    .Where(r => r["mode"]?.GetValue<string>() == "machine")
                    .Take(12)
                    .Reverse()
                    .ToList();
                foreach (var r in machRuns)
                {
                    var full = await Engine.GetAsync($"/api/run?id={Uri.EscapeDataString(r["id"]!.GetValue<string>())}");
                    if (gen != _openConversationGen) return;
                    loadedRuns.Add(full);
                }
                _hasMoreHistory = false;
            }
            else
            {
                ActiveMode = roomOrView.StartsWith("group:") ? "group" : "chat";
                string targetSession = sessionId ?? "latest";
                var roomData = await Engine.GetAsync($"/api/runs?room={Uri.EscapeDataString(roomOrView)}&session={Uri.EscapeDataString(targetSession)}");
                if (gen != _openConversationGen) return;
                CurrentSession = roomData["session"]?.GetValue<string>() ?? "main";
                CurrentEpoch = roomData["epoch"]?.GetValue<int>() ?? 0;

                ApplySessionsDropdown(roomData["sessions"]?.AsArray() ?? new JsonArray());

                var rawArr = roomData["runs"]?.AsArray() ?? new JsonArray();
                _hasMoreHistory = rawArr.Count >= 30;
                var roomRuns = rawArr
                    .OfType<JsonObject>()
                    .Reverse()
                    .ToList();
                foreach (var r in roomRuns)
                {
                    var full = await Engine.GetAsync($"/api/run?id={Uri.EscapeDataString(r["id"]!.GetValue<string>())}");
                    if (gen != _openConversationGen) return;
                    loadedRuns.Add(full);
                }
            }

            if (gen != _openConversationGen) return;
            ResetMessageStreamCache(clearAnimated: true);
            _conversationRuns.Clear();
            _conversationRuns.AddRange(loadedRuns);
            _currentRun = _conversationRuns.LastOrDefault();

            RestoreDraft();
            RenderQueueBar();
            UpdateHeaderAndMentions();
            UpdateScopeUi();
            RenderMessages(animateStage: true);
            RenderContacts();
            if (!string.IsNullOrEmpty(_drawerKind)) RenderDrawer();
        }
        catch (Exception ex)
        {
            if (gen == _openConversationGen)
            {
                ShowNotice("切换会话失败：" + ex.Message);
            }
        }
    }

    private async Task LoadOlderMessagesAsync()
    {
        if (_loadingMoreHistory || !_hasMoreHistory || CurrentView == "machine" || _conversationRuns.Count == 0) return;
        string oldestId = _conversationRuns[0]["id"]?.GetValue<string>() ?? "";
        if (string.IsNullOrEmpty(oldestId)) return;

        _loadingMoreHistory = true;
        try
        {
            double prevExtent = _messagesScroll.ExtentHeight;
            double prevOffset = _messagesScroll.VerticalOffset;

            var page = await Engine.GetAsync(
                $"/api/runs?room={Uri.EscapeDataString(CurrentView)}&session={Uri.EscapeDataString(CurrentSession)}&before={Uri.EscapeDataString(oldestId)}");
            var rawOlder = page["runs"]?.AsArray() ?? new JsonArray();
            _hasMoreHistory = rawOlder.Count >= 30;

            var fetched = new List<JsonObject>();
            foreach (var r in rawOlder.OfType<JsonObject>().Reverse())
            {
                string rid = r["id"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrEmpty(rid))
                {
                    fetched.Add(await Engine.GetAsync($"/api/run?id={Uri.EscapeDataString(rid)}"));
                }
            }
            if (fetched.Count > 0)
            {
                _conversationRuns.InsertRange(0, fetched);
                ResetMessageStreamCache(clearAnimated: false);
                RenderMessages(animateStage: false, scrollToBottom: false);
                _messagesScroll.UpdateLayout();
                double addedHeight = Math.Max(0, _messagesScroll.ExtentHeight - prevExtent);
                _messagesScroll.ScrollToVerticalOffset(prevOffset + addedHeight);
            }
            else
            {
                _hasMoreHistory = false;
                ResetMessageStreamCache(clearAnimated: false);
                RenderMessages(animateStage: false, scrollToBottom: false);
            }
        }
        catch (Exception ex) { ShowNotice(ex.Message); }
        finally { _loadingMoreHistory = false; }
    }

    private void ApplySessionsDropdown(JsonArray sessions)
    {
        _currentSessionsList = sessions;
        _sessionListStack.Children.Clear();
        bool currentLocalOnly = false;
        string currentBtnLabel = "1 · 最初的会话  ▾";
        int total = sessions.Count;

        for (int i = 0; i < total; i++)
        {
            if (sessions[i] is not JsonObject s) continue;
            string sid = s["id"]?.GetValue<string>() ?? "main";
            string title = s["title"]?.GetValue<string>() ?? "会话";
            bool loc = s["local_only"]?.GetValue<bool>() ?? false;
            bool selected = sid == CurrentSession;
            string itemLabel = $"{total - i} · {(loc ? "🔒 仅本地 · " : "")}{title}";

            if (selected)
            {
                currentLocalOnly = loc;
                string shortLabel = itemLabel.Length > 22 ? itemLabel[..22] + "…" : itemLabel;
                currentBtnLabel = $"{shortLabel}  ▾";
            }

            var rowBorder = new Border
            {
                Background = selected ? UiTheme.BrushHex("#252159") : Brushes.Transparent,
                BorderBrush = selected ? UiTheme.Spruce : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 6, 6, 6),
                Margin = new Thickness(0, 1, 0, 1),
                Cursor = Cursors.Hand,
            };

            var rowDock = new DockPanel { LastChildFill = true };

            var delBtn = new Border
            {
                Width = 24,
                Height = 22,
                CornerRadius = new CornerRadius(7),
                Background = Brushes.Transparent,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "删除此会话",
                Child = new TextBlock
                {
                    Text = "✕",
                    FontSize = 11,
                    Foreground = UiTheme.InkMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            };
            delBtn.MouseEnter += (_, _) =>
            {
                delBtn.Background = UiTheme.DangerSoft;
                ((TextBlock)delBtn.Child).Foreground = UiTheme.DangerText;
            };
            delBtn.MouseLeave += (_, _) =>
            {
                delBtn.Background = Brushes.Transparent;
                ((TextBlock)delBtn.Child).Foreground = UiTheme.InkMuted;
            };
            string capturedSid = sid;
            delBtn.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                await DeleteSessionAsync(capturedSid);
            };
            DockPanel.SetDock(delBtn, Dock.Right);
            rowDock.Children.Add(delBtn);

            var lbl = new TextBlock
            {
                Text = itemLabel,
                FontSize = 12.5,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = UiTheme.InkPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            rowDock.Children.Add(lbl);
            rowBorder.Child = rowDock;

            rowBorder.MouseEnter += (_, _) =>
            {
                if (!selected) rowBorder.Background = UiTheme.CardHover;
            };
            rowBorder.MouseLeave += (_, _) =>
            {
                if (!selected) rowBorder.Background = Brushes.Transparent;
            };
            rowBorder.MouseLeftButtonUp += async (_, _) =>
            {
                _sessionPopup.IsOpen = false;
                if (capturedSid != CurrentSession)
                {
                    await OpenConversationAsync(CurrentView, capturedSid);
                }
            };

            _sessionListStack.Children.Add(rowBorder);
        }

        _sessionPickerBtn.Content = currentBtnLabel;
        _sessionLocalCheck.IsChecked = currentLocalOnly;
    }

    private void UpdateHeaderAndMentions()
    {
        _selectedMentions.Clear();
        _mentionsBar.Children.Clear();

        if (CurrentView == "machine")
        {
            _headerAvatarHost.Child = new AvatarControl("builder", 38);
            _stageTitle.Text = "本机工作目录操作";
            _stageSubtitle.Text = string.IsNullOrEmpty(_workspacePath) ? "未选择目录" : _workspacePath;
            _mentionsBar.Visibility = Visibility.Collapsed;
            _teamGroupBtn.Visibility = Visibility.Collapsed;
            _sessionPickerBtn.Visibility = Visibility.Collapsed;
            _deleteSessionBtn.Visibility = Visibility.Collapsed;
            _resetCtxBtn.Visibility = Visibility.Collapsed;
            return;
        }

        _sessionPickerBtn.Visibility = Visibility.Visible;
        _deleteSessionBtn.Visibility = Visibility.Visible;
        _resetCtxBtn.Visibility = Visibility.Visible;

        if (CurrentView.StartsWith("group:"))
        {
            var grp = FindGroup(CurrentView[6..]);
            _headerAvatarHost.Child = new AvatarControl("group", 38);
            _stageTitle.Text = grp?["name"]?.GetValue<string>() ?? "星团群聊";
            var memArr = grp?["members"]?.AsArray() ?? new JsonArray();
            _stageSubtitle.Text = $"群聊 · {memArr.Count} 位小队成员共同在线";
            _teamGroupBtn.Visibility = Visibility.Collapsed;

            _mentionsBar.Visibility = Visibility.Visible;
            _mentionsBar.Children.Add(new TextBlock
            {
                Text = "@ 点名发言：",
                FontSize = 11.5,
                Foreground = UiTheme.InkMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            });
            foreach (var m in memArr)
            {
                string rid = m?.GetValue<string>() ?? "";
                var rObj = FindRole(rid);
                string rName = rObj?["name"]?.GetValue<string>() ?? rid;
                var chip = UiTheme.CreatePillButton($"@{rName}");
                chip.Padding = new Thickness(9, 2, 9, 2);
                chip.Margin = new Thickness(0, 0, 5, 3);
                chip.Click += (_, _) =>
                {
                    if (_selectedMentions.Contains(rid))
                    {
                        _selectedMentions.Remove(rid);
                        chip.Background = UiTheme.CardWhite;
                    }
                    else
                    {
                        _selectedMentions.Add(rid);
                        chip.Background = UiTheme.NebulaGradient;
                    }
                };
                _mentionsBar.Children.Add(chip);
            }
        }
        else
        {
            string rid = CurrentView.StartsWith("role:") ? CurrentView[5..] : "lead";
            var rObj = FindRole(rid);
            _headerAvatarHost.Child = new AvatarControl(rObj?["avatar"]?.GetValue<string>() ?? rid, 38);
            _stageTitle.Text = rObj?["name"]?.GetValue<string>() ?? rid;
            string rawDesc = rObj?["description"]?.GetValue<string>() ?? "";
            _stageSubtitle.Text = FriendlyPartnerDesc(rid, rawDesc);
            _mentionsBar.Visibility = Visibility.Collapsed;
            _teamGroupBtn.Visibility = rid == "lead" ? Visibility.Visible : Visibility.Collapsed;
        }

        if (ShellMode == "compact") _compactTitle.Text = $"✦ {_stageTitle.Text}";
    }

    private static string FriendlyPartnerDesc(string roleId, string fallback)
    {
        return roleId switch
        {
            "lead" => "主力总控 Agent · 统筹复杂任务、自动调度 dsv4.1 高并发子代理与全队协作",
            "companion" => "快速问答 Agent · 高效日常沟通、思路碰撞与轻量信息整理",
            "companion2" => "创意发散 Agent · 方案破局、产品点子生成与头脑风暴",
            "writer" => "技术与公文写手 · 方案文档、报告润色、结构化摘要与内容起草",
            "planner" => "任务规划 Agent · 拆解复杂目标、里程碑排期与依赖梳理",
            "research" => "深度调研 Agent · 多源联网检索、真实浏览器抓数与对比研报",
            "builder" => "代码实施 Agent · 架构开发、Bug 根因修复、脚本自动化与测试交付",
            "verifier" => "质量验收 Agent · 代码审查、边界漏洞排查与事实证据核验",
            _ => string.IsNullOrWhiteSpace(fallback) ? "你的专属星穹 AI Agent" : fallback,
        };
    }

    private void UpdateScopeUi()
    {
        bool isMachine = CurrentView == "machine";
        _machinePanel.Visibility = isMachine ? Visibility.Visible : Visibility.Collapsed;
        string machOp = (_machineToolCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "list";
        _machinePathInput.Visibility = machOp == "powershell" ? Visibility.Collapsed : Visibility.Visible;
        _machineOverwriteCheck.Visibility = machOp == "write" ? Visibility.Visible : Visibility.Collapsed;
        string folderLeaf = string.IsNullOrEmpty(_workspacePath) ? "选择文件夹" : "目录 · " + System.IO.Path.GetFileName(_workspacePath.TrimEnd('\\', '/'));
        _workspaceBtn.Content = folderLeaf;
        _workspaceBtn.ToolTip = _workspacePath;

        bool isSingleRole = CurrentView.StartsWith("role:");
        bool isLeadRoom = CurrentView == "role:lead";
        _modeMenuBtn.Visibility = isSingleRole ? Visibility.Visible : Visibility.Collapsed;
        string modeLabel = ActiveMode switch
        {
            "fanout" => "⚡ 高并发子代理 ▾",
            "dispatch" => "找某位伙伴 ▾",
            "swarm" => "全队合作 ▾",
            _ => "聊天方式 ▾",
        };
        Brush modeColor = ActiveMode == "fanout"
            ? UiTheme.BrushHex("#E9D5FF")
            : ActiveMode == "chat" ? UiTheme.InkSecondary : UiTheme.BrushHex("#C4B5FD");
        _modeMenuBtn.Content = UiTheme.CreateIconText("sparkles", modeLabel, modeColor, modeColor, 12, 11.8, ActiveMode == "fanout" ? FontWeights.SemiBold : FontWeights.Normal);
        _modeMenuBtn.Background = ActiveMode == "fanout"
            ? UiTheme.BrushHex("#25194D")
            : ActiveMode == "chat" ? Brushes.Transparent : UiTheme.SpruceSoft;
        _modeMenuBtn.BorderBrush = ActiveMode == "fanout"
            ? UiTheme.BrushHex("#7C3AED")
            : ActiveMode == "chat" ? Brushes.Transparent : UiTheme.BrushHex("#4B4096");
        _dispatchRoleCombo.Visibility = isLeadRoom && ActiveMode == "dispatch" ? Visibility.Visible : Visibility.Collapsed;

        bool sessLoc = _sessionLocalCheck.IsChecked == true;
        bool locMod = _localModelCheck.IsChecked == true;
        bool cloudTool = _cloudToolsCheck.IsChecked == true;
        string accessLabel = locMod ? "离线模式 ▾"
            : sessLoc ? "仅本机 ▾"
            : cloudTool ? "已授权目录 ▾"
            : "权限 ▾";
        Brush accessColor = (locMod || sessLoc || cloudTool) ? UiTheme.AmberText : UiTheme.InkSecondary;
        _accessMenuBtn.Content = UiTheme.CreateIconText("shield", accessLabel, accessColor, accessColor, 12.2, 11.8);
        _accessMenuBtn.Background = (locMod || sessLoc || cloudTool) ? UiTheme.AmberSoft : Brushes.Transparent;
        _accessMenuBtn.BorderBrush = (locMod || sessLoc || cloudTool) ? UiTheme.AmberBorder : Brushes.Transparent;

        _attachBtn.Visibility = isMachine ? Visibility.Collapsed : Visibility.Visible;
        _contextRefBtn.Visibility = isMachine ? Visibility.Collapsed : Visibility.Visible;
        _webSearchBtn.Visibility = isMachine ? Visibility.Collapsed : Visibility.Visible;
        _computerUseBtn.Visibility = isMachine ? Visibility.Collapsed : Visibility.Visible;

        bool webOn = _webSearchEnabled && !locMod;
        _webSearchBtn.Content = UiTheme.CreateIconText("globe", webOn ? "联网已开" : "联网", webOn ? UiTheme.Lagoon : UiTheme.InkSecondary, webOn ? UiTheme.Lagoon : UiTheme.InkSecondary, 12.5, 11.8, webOn ? FontWeights.SemiBold : FontWeights.Normal);
        _webSearchBtn.Background = webOn ? UiTheme.LagoonSoft : Brushes.Transparent;
        _webSearchBtn.BorderBrush = webOn ? UiTheme.BrushHex("#2C5E9E") : Brushes.Transparent;

        _computerUseBtn.Content = UiTheme.CreateIconText("monitor", _computerUseEnabled ? "操控已开" : "电脑操控", _computerUseEnabled ? Brushes.White : UiTheme.InkSecondary, _computerUseEnabled ? Brushes.White : UiTheme.InkSecondary, 12.5, 11.8, _computerUseEnabled ? FontWeights.SemiBold : FontWeights.Normal);
        _computerUseBtn.Background = _computerUseEnabled ? UiTheme.NebulaGradient : Brushes.Transparent;
        _computerUseBtn.BorderBrush = _computerUseEnabled ? UiTheme.BrushHex("#8F7EFF") : Brushes.Transparent;
        _attachmentsBar.Visibility = !isMachine && _pendingAttachments.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        _promptPlaceholder.Text = isMachine
            ? (machOp == "powershell" ? "输入要运行的命令（Ctrl+Enter 执行）…" : machOp == "write" ? "输入要写入文件的内容（Ctrl+Enter 执行）…" : "点右侧直接查看文件夹…")
            : _computerUseEnabled
                ? $"电脑操控已开启：直接让{_stageTitle.Text}看屏幕、点软件、整理桌面或运行命令…"
                : $"问{_stageTitle.Text}任何事，也可 Ctrl+V 贴截图或拖入文件…";

        string subModel = _subagentConfig["model"]?.GetValue<string>() ?? "deepseek-v4.1-flash";
        int subConc = _subagentConfig["max_concurrency"]?.GetValue<int>() ?? 6;
        bool subReady = _subagentConfig["ready"]?.GetValue<bool>() ?? false;
        bool subOn = _subagentConfig["enabled"]?.GetValue<bool>() ?? true;

        _scopeFootText.Text = isMachine
            ? $"进阶文件夹工具 · {(string.IsNullOrEmpty(_workspacePath) ? "默认文件夹" : _workspacePath)}"
            : _computerUseEnabled
                ? "电脑操控已开启 · 看屏幕/键鼠/文件与命令均就绪（敏感操作前先征得你同意）"
                : (isSingleRole && ActiveMode == "fanout")
                    ? $"⚡ 高并发子代理模式 · 主脑拆单 → {subModel}（上限 {subConc} 路并发）→ 主脑整合交付"
                    : sessLoc ? "仅本机保存 · 本话题不会同步到云端"
                    : locMod ? "本地离线大脑 · 断网也能私密畅聊"
                    : (subReady && subOn)
                        ? $"星穹原生引擎就绪 · 固定 {subModel} 子代理池（{subConc} 路并发）已待命"
                        : "星穹原生引擎就绪 · 点「电脑操控」可解锁桌面控制";

        UpdateSendEnabled();
    }

    private bool IsCurrentRoomBusy()
    {
        return _conversationRuns.Any(r => r["status"]?.GetValue<string>() is "running" or "waiting_pc")
            || _currentRun?["status"]?.GetValue<string>() is "running" or "waiting_pc";
    }

    private string CurrentConvKey() => CurrentView + "::" + CurrentSession;

    private int CurrentQueueCount()
        => _queuedByConv.TryGetValue(CurrentConvKey(), out var list) ? list.Count : 0;

    private void UpdateSendEnabled()
    {
        bool busyInRoom = IsCurrentRoomBusy();
        _stopRunBtn.Visibility = busyInRoom ? Visibility.Visible : Visibility.Collapsed;
        if (CurrentView == "machine")
        {
            string op = (_machineToolCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "list";
            bool needsText = op is "write" or "powershell";
            _sendBtn.IsEnabled = !busyInRoom && (!needsText || !string.IsNullOrWhiteSpace(_promptInput.Text));
            if (_sendBtnVisualTag != "send")
            {
                _sendBtnVisualTag = "send";
                _sendBtn.Content = UiTheme.CreateIconText("send", "发送", Brushes.White, Brushes.White, 12.5, 12.4, FontWeights.SemiBold);
                _sendBtn.ToolTip = "执行工具命令";
            }
        }
        else
        {
            bool hasContent = !string.IsNullOrWhiteSpace(_promptInput.Text) || _pendingAttachments.Count > 0;
            int qCount = CurrentQueueCount();
            bool willQueue = busyInRoom || qCount > 0;
            _sendBtn.IsEnabled = hasContent;
            string desiredTag = willQueue ? $"queue:{qCount}" : "send";
            if (_sendBtnVisualTag != desiredTag)
            {
                _sendBtnVisualTag = desiredTag;
                if (willQueue)
                {
                    string lbl = qCount > 0 ? $"排队 ({qCount + 1})" : "排队发送";
                    _sendBtn.Content = UiTheme.CreateIconText("queue", lbl, Brushes.White, Brushes.White, 12.5, 12.2, FontWeights.SemiBold);
                    _sendBtn.ToolTip = "当前伙伴正在回复，点击或按 Enter 加入待发队列，回复完毕后自动按顺序发送";
                }
                else
                {
                    _sendBtn.Content = UiTheme.CreateIconText("send", "发送", Brushes.White, Brushes.White, 12.5, 12.4, FontWeights.SemiBold);
                    _sendBtn.ToolTip = "发送消息（Enter）";
                }
            }
        }
    }

    // =====================================================================
    // Rendering Contacts, Recent List & Conversation Stream
    // =====================================================================
    private void UpdateDirectoryTabs()
    {
        _tabPrivateBtn.Background = _directoryTab == "private" ? UiTheme.NebulaGradient : UiTheme.CardWhite;
        _tabPrivateBtn.Foreground = _directoryTab == "private" ? Brushes.White : UiTheme.InkPrimary;
        _tabGroupsBtn.Background = _directoryTab == "groups" ? UiTheme.NebulaGradient : UiTheme.CardWhite;
        _tabGroupsBtn.Foreground = _directoryTab == "groups" ? Brushes.White : UiTheme.InkPrimary;
    }

    private void RenderContacts()
    {
        string q = _searchBox.Text.Trim().ToLowerInvariant();
        _contactsList.Children.Clear();

        if (_directoryTab == "private")
        {
            // Pinned Companion Realtime Voice 3D Card
            if (string.IsNullOrEmpty(q) || "小伴实时语音打电话".Contains(q))
            {
                var dock = new DockPanel();
                var palAv = new AvatarControl("pal", 34) { Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(palAv, Dock.Left);
                dock.Children.Add(palAv);
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var topLine = new DockPanel();
                var tag = new Border
                {
                    Background = UiTheme.LagoonSoft,
                    BorderBrush = UiTheme.BrushHex("#28558F"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(7, 2, 7, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = UiTheme.CreateIconText("phone", "打电话", UiTheme.Lagoon, UiTheme.Lagoon, 10.5, 10.8, FontWeights.SemiBold),
                };
                DockPanel.SetDock(tag, Dock.Right);
                topLine.Children.Add(tag);
                topLine.Children.Add(new TextBlock { Text = "小伴", FontWeight = FontWeights.Bold, FontSize = 13.4, Foreground = UiTheme.InkPrimary, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(topLine);
                sp.Children.Add(new TextBlock
                {
                    Text = "随时语音通话 · 边聊还能干别的",
                    FontSize = 11.2,
                    Foreground = UiTheme.Lagoon,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 2, 0),
                });
                dock.Children.Add(sp);
                var palCard3D = new Starry3DCard(dock, "#38BDF8")
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 8),
                    CornerRadius = new CornerRadius(14),
                };
                palCard3D.MouseLeftButtonUp += async (_, _) => await OpenVoiceStudioAsync();
                _contactsList.Children.Add(palCard3D);
            }

            foreach (var item in _roles)
            {
                if (item is not JsonObject r) continue;
                string rid = r["id"]?.GetValue<string>() ?? "";
                string rName = r["name"]?.GetValue<string>() ?? rid;
                string desc = FriendlyPartnerDesc(rid, r["description"]?.GetValue<string>() ?? "");
                if (!string.IsNullOrEmpty(q) && !rName.ToLowerInvariant().Contains(q) && !desc.ToLowerInvariant().Contains(q))
                    continue;

                string roomKey = "role:" + rid;
                string snippet = LatestSnippetForRoom(roomKey) ?? desc;
                bool active = CurrentView == roomKey;
                bool running = _activeRuns.Any(a => a?["room"]?.GetValue<string>() == roomKey);

                _contactsList.Children.Add(CreateContactCard(
                    r["avatar"]?.GetValue<string>() ?? rid,
                    rName,
                    snippet,
                    active,
                    running,
                    async () => await OpenConversationAsync(roomKey)));
            }
        }
        else
        {
            foreach (var item in _groups)
            {
                if (item is not JsonObject g) continue;
                string gid = g["id"]?.GetValue<string>() ?? "";
                string gName = g["name"]?.GetValue<string>() ?? gid;
                int cnt = g["members"]?.AsArray().Count ?? 0;
                if (!string.IsNullOrEmpty(q) && !gName.ToLowerInvariant().Contains(q)) continue;

                string roomKey = "group:" + gid;
                string snippet = LatestSnippetForRoom(roomKey) ?? $"{cnt} 位成员协作群组";
                bool active = CurrentView == roomKey;
                bool running = _activeRuns.Any(a => a?["room"]?.GetValue<string>() == roomKey);

                var card = CreateContactCard("group", gName, snippet, active, running, async () => await OpenConversationAsync(roomKey));
                var editMenu = new ContextMenu { Background = UiTheme.CardWhite, Foreground = UiTheme.InkPrimary };
                var mi = new MenuItem { Header = "管理群聊成员…", Foreground = UiTheme.InkPrimary };
                mi.Click += (_, _) => OpenGroupEditor(g);
                editMenu.Items.Add(mi);
                card.ContextMenu = editMenu;
                _contactsList.Children.Add(card);
            }
        }

        // Global Chat History Search Results Section (when query is non-empty)
        if (!string.IsNullOrEmpty(q))
        {
            var hitsHeader = new TextBlock
            {
                Text = _searchHistoryHits.Count > 0 ? $"🔍 聊天记录匹配（{_searchHistoryHits.Count}）" : "🔍 聊天记录匹配",
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.Lagoon,
                Margin = new Thickness(4, 10, 4, 6),
            };
            _contactsList.Children.Add(hitsHeader);

            if (_searchHistoryHits.Count == 0)
            {
                _contactsList.Children.Add(new TextBlock
                {
                    Text = _searchLastQuery == _searchBox.Text.Trim() ? "未找到包含该关键词的历史聊天" : "正在检索历史聊天…",
                    FontSize = 11.5,
                    Foreground = UiTheme.InkMuted,
                    Margin = new Thickness(6, 0, 4, 6),
                });
            }
            else
            {
                foreach (var hit in _searchHistoryHits.OfType<JsonObject>())
                {
                    string hRoom = hit["room"]?.GetValue<string>() ?? "role:lead";
                    string hSess = hit["session"]?.GetValue<string>() ?? "main";
                    string hSrc = hit["source"]?.GetValue<string>() ?? "对话";
                    string hSnip = hit["snippet"]?.GetValue<string>() ?? "";
                    string hTitle = RoomDisplayName(hRoom);
                    var hitCard = new Border
                    {
                        Background = SpatialGlass.IslandSurface(168, 144),
                        BorderBrush = SpatialGlass.GlassRimBrush(46, 14),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(11),
                        Padding = new Thickness(10, 7, 10, 7),
                        Margin = new Thickness(0, 0, 0, 5),
                        Cursor = Cursors.Hand,
                    };
                    hitCard.MouseEnter += (_, _) => hitCard.BorderBrush = UiTheme.Lagoon;
                    hitCard.MouseLeave += (_, _) => hitCard.BorderBrush = SpatialGlass.GlassRimBrush(46, 14);
                    var hs = new StackPanel();
                    var hTop = new DockPanel();
                    var srcTag = UiTheme.CreateBadge(hSrc, UiTheme.SpruceSoft, UiTheme.Lagoon);
                    DockPanel.SetDock(srcTag, Dock.Right);
                    hTop.Children.Add(srcTag);
                    hTop.Children.Add(new TextBlock
                    {
                        Text = hTitle,
                        FontSize = 12,
                        FontWeight = FontWeights.Bold,
                        Foreground = UiTheme.InkPrimary,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center,
                    });
                    hs.Children.Add(hTop);
                    hs.Children.Add(new TextBlock
                    {
                        Text = hSnip,
                        FontSize = 11.2,
                        Foreground = UiTheme.InkSecondary,
                        TextWrapping = TextWrapping.Wrap,
                        MaxHeight = 36,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 3, 0, 0),
                    });
                    hitCard.Child = hs;
                    hitCard.MouseLeftButtonUp += async (_, _) =>
                    {
                        await OpenConversationAsync(hRoom, hSess);
                    };
                    _contactsList.Children.Add(hitCard);
                }
            }
        }
    }

    private async Task RunGlobalHistorySearchAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            _searchHistoryHits = new JsonArray();
            _searchLastQuery = "";
            RenderContacts();
            return;
        }
        try
        {
            var res = await Engine.GetAsync($"/api/search?q={Uri.EscapeDataString(query)}");
            if (_searchBox.Text.Trim() != query) return;
            _searchLastQuery = query;
            _searchHistoryHits = res["results"]?.AsArray() ?? new JsonArray();
            RenderContacts();
        }
        catch
        {
            // Keep UI smooth if search fails transiently
        }
    }

    private Border CreateContactCard(string avatarKey, string name, string snippet, bool selected, bool running, Func<Task> onSelect)
    {
        var card = new Border
        {
            Background = selected ? UiTheme.MakeLinear("#1E2754", "#262C63", 25) : Brushes.Transparent,
            BorderBrush = selected ? UiTheme.BrushHex("#6D5DFB") : Brushes.Transparent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 4),
            Cursor = Cursors.Hand,
        };
        if (!selected)
        {
            card.MouseEnter += (_, _) => { if (card.BorderBrush == Brushes.Transparent) card.Background = UiTheme.CardHover; };
            card.MouseLeave += (_, _) => { if (card.BorderBrush == Brushes.Transparent) card.Background = Brushes.Transparent; };
        }

        var dock = new DockPanel();
        var av = new AvatarControl(avatarKey, 34) { Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(av, Dock.Left);
        dock.Children.Add(av);

        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleDock = new DockPanel();
        if (running)
        {
            var pulseDot = new Ellipse { Width = 8, Height = 8, Fill = UiTheme.Lagoon, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(pulseDot, Dock.Right);
            titleDock.Children.Add(pulseDot);
        }
        titleDock.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 13.2,
            FontWeight = selected ? FontWeights.Bold : FontWeights.SemiBold,
            Foreground = UiTheme.InkPrimary,
        });
        sp.Children.Add(titleDock);
        sp.Children.Add(new TextBlock
        {
            Text = snippet.Replace("\r", " ").Replace("\n", " "),
            FontSize = 11.5,
            Foreground = selected ? UiTheme.InkSecondary : UiTheme.InkMuted,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0),
        });
        dock.Children.Add(sp);
        card.Child = dock;
        card.UseLayoutRounding = true;
        card.SnapsToDevicePixels = true;
        card.MouseLeftButtonUp += async (_, _) => await onSelect();
        return card;
    }

    private void RenderRecentSessions()
    {
        _recentList.Children.Clear();
        var seen = new HashSet<string>();
        foreach (var item in _recentRuns)
        {
            if (item is not JsonObject r) continue;
            string room = r["room"]?.GetValue<string>() ?? "";
            string sess = r["session"]?.GetValue<string>() ?? "main";
            if (string.IsNullOrEmpty(room)) continue;
            string key = $"{room}::{sess}";
            if (!seen.Add(key)) continue;

            string prompt = r["prompt"]?.GetValue<string>() ?? "对话";
            string badgeName = RoomDisplayName(room);

            var row = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand,
            };
            row.MouseEnter += (_, _) => row.Background = UiTheme.CardHover;
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;

            var dock = new DockPanel();
            var pill = UiTheme.CreateBadge(badgeName, UiTheme.SpruceSoft, UiTheme.BrushHex("#B4A6FF"));
            DockPanel.SetDock(pill, Dock.Right);
            dock.Children.Add(pill);
            dock.Children.Add(new TextBlock
            {
                Text = prompt.Replace("\n", " "),
                FontSize = 11.8,
                Foreground = UiTheme.InkSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            });
            row.Child = dock;
            row.MouseLeftButtonUp += async (_, _) => await OpenConversationAsync(room, sess);
            _recentList.Children.Add(row);
            if (seen.Count >= 4) break;
        }
    }

    private void StopActiveTypewriter()
    {
        _typewriterTimer.Stop();
        _streamRunId = null;
        _streamMode = "";
        _streamGroupRoleId = null;
        _streamGroupSpokenCount = 0;
        _streamCardStack = null;
        _streamBodyHost = null;
        _streamTextBlock = null;
        _streamLiveBadge = null;
        _streamProvenanceHost = null;
        _streamTargetText = "";
        _streamShownLen = 0;
        _streamCharBudget = 0;
        _streamFinalizing = false;
        _streamPendingFinalRun = null;
    }

    private void ResetMessageStreamCache(bool clearAnimated)
    {
        StopActiveTypewriter();
        _renderedTurnNodes.Clear();
        _renderedTurnSignatures.Clear();
        _renderedTurnOrder.Clear();
        if (clearAnimated) _animatedTurnIds.Clear();
        _renderedStageHeaderSig = "";
        _trailingEpochDivider = null;
        _lastRenderSignature = "";
    }

    private bool IsMessagesNearBottom()
    {
        if (_messagesScroll.ScrollableHeight <= 4) return true;
        return (_messagesScroll.ExtentHeight - _messagesScroll.VerticalOffset - _messagesScroll.ViewportHeight) < 96;
    }

    private static string ExtractSingleLiveText(JsonObject run)
    {
        var liveArr = run["live"]?.AsArray();
        if (liveArr == null || liveArr.Count == 0) return "";
        var sb = new StringBuilder();
        foreach (var item in liveArr.OfType<JsonObject>())
        {
            string kind = item["kind"]?.GetValue<string>() ?? "reply";
            if (kind == "command") continue;
            string t = item["text"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrEmpty(t))
            {
                if (sb.Length > 0 && !t.StartsWith('\n') && sb[^1] != '\n')
                {
                    // 同角色连续增量直接拼接，不同块间按原文本保持连贯
                }
                sb.Append(t);
            }
        }
        return sb.ToString();
    }

    private static string ExtractGroupRoleLiveText(JsonObject run, string roleId)
    {
        var liveArr = run["live"]?.AsArray();
        if (liveArr == null || liveArr.Count == 0) return "";
        var sb = new StringBuilder();
        foreach (var item in liveArr.OfType<JsonObject>())
        {
            if (!string.Equals(item["role"]?.GetValue<string>(), roleId, StringComparison.OrdinalIgnoreCase)) continue;
            string kind = item["kind"]?.GetValue<string>() ?? "reply";
            if (kind == "command") continue;
            string t = item["text"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrEmpty(t)) sb.Append(t);
        }
        return sb.ToString();
    }

    private static int CountGroupSpokenEvents(JsonArray events)
    {
        int cnt = 0;
        foreach (var ev in events.OfType<JsonObject>())
        {
            string ep = ev["phase"]?.GetValue<string>() ?? "";
            if (ep is "group" or "error" or "verification_required") cnt++;
        }
        return cnt;
    }

    private static string ComputeSingleTurnSignature(JsonObject r)
    {
        string rid = r["id"]?.GetValue<string>() ?? "";
        string st = r["status"]?.GetValue<string>() ?? "";
        string mode = r["mode"]?.GetValue<string>() ?? "";
        int evCnt = r["events"]?.AsArray().Count ?? 0;
        int attCnt = r["attachments"]?.AsArray().Count ?? 0;
        bool hasApp = r["approval"] != null;
        int resLen = r["result"]?.GetValue<string>()?.Length ?? 0;
        int errLen = r["error"]?.GetValue<string>()?.Length ?? 0;
        int liveLen = r["live"]?.ToJsonString()?.Length ?? 0;
        string execLbl = r["execution_label"]?.GetValue<string>() ?? "";
        return $"{rid}|{st}|{mode}|{evCnt}|{attCnt}|{hasApp}|{resLen}|{errLen}|{liveLen}|{execLbl}";
    }

    private bool TryUpdateActiveStreamInPlace(JsonObject run)
    {
        string rid = run["id"]?.GetValue<string>() ?? "";
        if (rid != _streamRunId || _streamTextBlock == null || _streamBodyHost == null || _streamCardStack == null)
            return false;

        string status = run["status"]?.GetValue<string>() ?? "";
        string mode = run["mode"]?.GetValue<string>() ?? "chat";
        string result = run["result"]?.GetValue<string>() ?? "";
        string error = run["error"]?.GetValue<string>() ?? "";
        var events = run["events"]?.AsArray() ?? new JsonArray();

        // 若出现审批、等待电脑、报错、派单切换、新建群聊或验证提示，需要替换该单回合卡片（不清空整个消息流）
        if (status == "waiting_pc" || run["approval"] != null || !string.IsNullOrEmpty(error))
        {
            StopActiveTypewriter();
            return false;
        }

        if (_streamMode == "group")
        {
            if (mode != "group" || status != "running" || string.IsNullOrEmpty(_streamGroupRoleId))
            {
                StopActiveTypewriter();
                return false;
            }
            if (CountGroupSpokenEvents(events) != _streamGroupSpokenCount)
            {
                StopActiveTypewriter();
                return false;
            }
            string liveText = ExtractGroupRoleLiveText(run, _streamGroupRoleId);
            if (!string.IsNullOrEmpty(liveText) && (liveText.Length >= _streamTargetText.Length || !_streamTargetText.StartsWith(liveText)))
            {
                _streamTargetText = liveText;
                if (!_typewriterTimer.IsEnabled && _streamShownLen < _streamTargetText.Length)
                {
                    _typewriterTimer.Start();
                }
            }
            InPlaceStreamUpdateCountForTest++;
            return true;
        }

        // 单人流式卡片（chat / lead_routing）
        bool isDelegated = mode is "dispatch" or "swarm"
            || events.OfType<JsonObject>().Any(e => e["phase"]?.GetValue<string>() is "assign" or "work");
        bool hasSpecialCta = events.OfType<JsonObject>().Any(e => e["phase"]?.GetValue<string>() is "group_created" or "verification_required");
        if (mode == "group" || isDelegated || hasSpecialCta)
        {
            StopActiveTypewriter();
            return false;
        }

        if (status == "running")
        {
            string liveText = ExtractSingleLiveText(run);
            // 防抖保护：绝不因为后端切换瞬间的空 live 回退到占位文字，彻底杜绝闪烁
            if (!string.IsNullOrEmpty(liveText) && (liveText.Length >= _streamTargetText.Length || !_streamTargetText.StartsWith(liveText)))
            {
                _streamTargetText = liveText;
                if (!_typewriterTimer.IsEnabled && _streamShownLen < _streamTargetText.Length)
                {
                    _typewriterTimer.Start();
                }
            }
            else if (string.IsNullOrEmpty(liveText) && _streamShownLen == 0)
            {
                // 主脑尚未正式吐字但子代理池正在高并发运转时，实时把并发进度反馈在卡片上
                var subEv = events.OfType<JsonObject>().LastOrDefault(e =>
                    e["phase"]?.GetValue<string>() is "subagent_batch" or "subagent_done" or "subagent_error");
                if (subEv != null)
                {
                    string stTxt = (subEv["text"]?.GetValue<string>() ?? "").Trim();
                    if (!string.IsNullOrEmpty(stTxt))
                    {
                        if (stTxt.Length > 130) stTxt = stTxt[..130] + "…";
                        _streamTextBlock.Text = stTxt.StartsWith("⚡") || stTxt.StartsWith("🧠") ? stTxt : "⚡ " + stTxt;
                        _streamTextBlock.Foreground = UiTheme.BrushHex("#C4B5FD");
                    }
                }
            }
            InPlaceStreamUpdateCountForTest++;
            return true;
        }

        if (status is "done" or "partial")
        {
            _streamPendingFinalRun = run;
            _streamFinalizing = true;
            if (!string.IsNullOrEmpty(result))
            {
                if (result.Length >= _streamShownLen)
                {
                    _streamTargetText = result;
                }
                else
                {
                    _streamTargetText = result;
                    _streamShownLen = result.Length;
                }
            }
            InPlaceStreamUpdateCountForTest++;
            if (_streamShownLen < _streamTargetText.Length)
            {
                if (!_typewriterTimer.IsEnabled) _typewriterTimer.Start();
            }
            else
            {
                FinalizeActiveStreamCardInPlace();
            }
            return true;
        }

        StopActiveTypewriter();
        return false;
    }

    private void OnTypewriterTick()
    {
        if (_streamTextBlock == null || string.IsNullOrEmpty(_streamRunId))
        {
            _typewriterTimer.Stop();
            return;
        }

        int targetLen = _streamTargetText.Length;
        if (_streamShownLen < targetLen)
        {
            int backlog = targetLen - _streamShownLen;
            // 匀速丝滑吐字节奏（25ms/帧）：
            // 正常流式保持约 38~68 字/秒 的稳定舒适流速；大段到达时平滑加速追赶，绝不瞬跳闪烁
            double charsPerSec = _streamFinalizing
                ? Math.Clamp(Math.Max(56.0, backlog / 0.72), 56.0, 420.0)
                : Math.Clamp(38.0 + backlog * 0.85, 38.0, 220.0);
            _streamCharBudget += charsPerSec * _typewriterTimer.Interval.TotalSeconds;
            int step = (int)Math.Floor(_streamCharBudget);
            if (step >= 1)
            {
                _streamCharBudget -= step;
                int nextLen = Math.Min(targetLen, _streamShownLen + step);
                // 避免拆断 UTF-16 代理对（如 Emoji）
                if (nextLen < targetLen && char.IsHighSurrogate(_streamTargetText[nextLen - 1]))
                {
                    nextLen = Math.Min(targetLen, nextLen + 1);
                }

                bool stickToBottom = IsMessagesNearBottom();
                _streamShownLen = nextLen;
                _streamTextBlock.Foreground = UiTheme.InkPrimary;
                bool showCaret = !_streamFinalizing || _streamShownLen < targetLen;
                _streamTextBlock.Text = showCaret
                    ? _streamTargetText.Substring(0, _streamShownLen) + " ▍"
                    : _streamTargetText;
                if (_streamLiveBadge != null && _streamLiveBadge.Visibility != Visibility.Visible)
                {
                    _streamLiveBadge.Visibility = Visibility.Visible;
                }
                TypewriterTickAdvanceCountForTest++;
                if (stickToBottom)
                {
                    _messagesScroll.ScrollToEnd();
                }
            }
        }

        if (_streamFinalizing && _streamShownLen >= targetLen)
        {
            FinalizeActiveStreamCardInPlace();
        }
        else if (!_streamFinalizing && _streamShownLen >= targetLen)
        {
            // 等待下一波后端增量到达时先暂停空转计时器，省电且保持光标停留
            _typewriterTimer.Stop();
        }
    }

    private void FinalizeActiveStreamCardInPlace()
    {
        var finalRun = _streamPendingFinalRun;
        var bodyHost = _streamBodyHost;
        var cardStack = _streamCardStack;
        var liveBadge = _streamLiveBadge;
        var provHost = _streamProvenanceHost;
        string primaryRole = _streamPrimaryRoleId;
        string? rid = _streamRunId;
        StopActiveTypewriter();

        if (finalRun == null || bodyHost == null || cardStack == null || string.IsNullOrEmpty(rid))
            return;

        bool stickToBottom = IsMessagesNearBottom();
        string finalText = finalRun["result"]?.GetValue<string>() ?? "";
        string prompt = finalRun["prompt"]?.GetValue<string>() ?? "";
        var events = finalRun["events"]?.AsArray() ?? new JsonArray();

        if (liveBadge != null)
        {
            liveBadge.Visibility = Visibility.Collapsed;
        }
        if (provHost != null)
        {
            provHost.Child = CreateRoleProvenanceBadge(finalRun, primaryRole);
        }

        // 就地升级为富文本 Markdown：不动消息列表、不动头像与卡片外壳，零闪烁！
        bodyHost.Children.Clear();
        bodyHost.Children.Add(UiTheme.CreateMarkdownElement(finalText, UiTheme.InkPrimary, 13.5));

        var ctaRow = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
        if (!string.IsNullOrWhiteSpace(finalText))
        {
            var copyReplyChip = CreateCopyActionChip("复制回复", finalText);
            copyReplyChip.Margin = new Thickness(0, 0, 4, 0);
            ctaRow.Children.Add(copyReplyChip);
        }
        if (CurrentView != "machine" && !string.IsNullOrWhiteSpace(prompt))
        {
            var regenChip = CreateMicroActionChip("refresh", "重新回答", "用相同问题和上下文再回答一次", () => _ = RegenerateRunAsync(finalRun));
            regenChip.Margin = new Thickness(0, 0, 6, 0);
            ctaRow.Children.Add(regenChip);
        }
        if (ctaRow.Children.Count > 0)
        {
            cardStack.Children.Add(ctaRow);
        }
        if (events.Count > 2)
        {
            var traceEl = CreateStarryStepTrace(events);
            traceEl.Margin = new Thickness(0, 8, 0, 0);
            cardStack.Children.Add(traceEl);
        }

        _renderedTurnSignatures[rid] = ComputeSingleTurnSignature(finalRun);
        _lastRenderSignature = JsonSerializerSignature() + "|" + _hasMoreHistory;

        if (stickToBottom)
        {
            _messagesScroll.ScrollToEnd();
        }
        UpdateSendEnabled();
    }

    private void RenderMessages(bool animateStage = false, bool scrollToBottom = true)
    {
        string sig = JsonSerializerSignature() + "|" + _hasMoreHistory;
        if (!animateStage && sig == _lastRenderSignature) return;
        _lastRenderSignature = sig;

        var lastRun = _conversationRuns.LastOrDefault();
        bool busyOrError = lastRun != null && (
            lastRun["status"]?.GetValue<string>() is "running" or "waiting_pc" or "failed"
            || lastRun["approval"] != null
            || !string.IsNullOrEmpty(lastRun["error"]?.GetValue<string>()));
        _inChatMagicBar.Visibility = (_conversationRuns.Count > 0 && CurrentView != "machine" && !busyOrError)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (_conversationRuns.Count == 0)
        {
            StopActiveTypewriter();
            _renderedTurnNodes.Clear();
            _renderedTurnSignatures.Clear();
            _renderedTurnOrder.Clear();
            _trailingEpochDivider = null;
            _renderedStageHeaderSig = $"{CurrentView}|{CurrentSession}|{CurrentEpoch}|{_hasMoreHistory}|empty";
            _messagesPanel.Children.Clear();
            RenderEmptyHero();
            if (animateStage) UiMotion.CrossfadeStage(_messagesPanel);
            return;
        }

        string headerSig = $"{CurrentView}|{CurrentSession}|{_hasMoreHistory}|nonempty";
        bool orderMatches = _renderedTurnOrder.Count <= _conversationRuns.Count;
        if (orderMatches)
        {
            for (int i = 0; i < _renderedTurnOrder.Count; i++)
            {
                string cid = _conversationRuns[i]["id"]?.GetValue<string>() ?? $"idx_{i}";
                if (_renderedTurnOrder[i] != cid)
                {
                    orderMatches = false;
                    break;
                }
            }
        }

        bool needFullRebuild = animateStage
            || headerSig != _renderedStageHeaderSig
            || _renderedTurnOrder.Count == 0
            || !orderMatches;

        if (needFullRebuild)
        {
            StopActiveTypewriter();
            _renderedTurnNodes.Clear();
            _renderedTurnSignatures.Clear();
            _renderedTurnOrder.Clear();
            _trailingEpochDivider = null;
            _renderedStageHeaderSig = headerSig;
            _messagesPanel.Children.Clear();
            FullMessageRebuildCountForTest++;

            if (_hasMoreHistory && CurrentView != "machine")
            {
                var moreBtn = UiTheme.CreatePillButton("↑ 加载更早的历史消息", lagoon: true);
                moreBtn.HorizontalAlignment = HorizontalAlignment.Center;
                moreBtn.Margin = new Thickness(0, 2, 0, 14);
                moreBtn.Click += async (_, _) => await LoadOlderMessagesAsync();
                _messagesPanel.Children.Add(moreBtn);
            }

            int prevEpoch = _conversationRuns[0]["epoch"]?.GetValue<int>() ?? 0;
            for (int idx = 0; idx < _conversationRuns.Count; idx++)
            {
                var run = _conversationRuns[idx];
                string rid = run["id"]?.GetValue<string>() ?? $"idx_{idx}";
                int ep = run["epoch"]?.GetValue<int>() ?? 0;
                if (ep > prevEpoch)
                {
                    _messagesPanel.Children.Add(CreateEpochDivider("✦ 以上为历史记录 · 新对话上下文从这里开始 ✦"));
                    prevEpoch = ep;
                }
                bool isLast = idx == _conversationRuns.Count - 1;
                var turnCard = BuildRunTurnElement(run, bindLiveStream: isLast);
                _renderedTurnNodes[rid] = turnCard;
                _renderedTurnSignatures[rid] = ComputeSingleTurnSignature(run);
                _renderedTurnOrder.Add(rid);
                if (animateStage)
                {
                    _animatedTurnIds.Add(rid);
                }
                else if (scrollToBottom && isLast && _animatedTurnIds.Add(rid))
                {
                    UiMotion.SlideFadeIn(turnCard, fromY: 10, durationMs: 180);
                }
                _messagesPanel.Children.Add(turnCard);
            }

            if (CurrentEpoch > prevEpoch)
            {
                _trailingEpochDivider = CreateEpochDivider("✦ 上下文已清空 · 接下来的消息不携带上方历史 ✦");
                _messagesPanel.Children.Add(_trailingEpochDivider);
            }

            if (animateStage) UiMotion.CrossfadeStage(_messagesPanel);
            if (scrollToBottom) _messagesScroll.ScrollToEnd();
            return;
        }

        // 零闪烁增量路径：不清空 _messagesPanel、不重建历史气泡、不重复触发淡入动画！
        for (int idx = 0; idx < _conversationRuns.Count; idx++)
        {
            var run = _conversationRuns[idx];
            string rid = run["id"]?.GetValue<string>() ?? $"idx_{idx}";
            bool isLast = idx == _conversationRuns.Count - 1;

            // 1. 正在就地打字机输出的活卡片 -> 仅喂入增量文本，零控件销毁重建
            if (rid == _streamRunId && TryUpdateActiveStreamInPlace(run))
            {
                continue;
            }

            string turnSig = ComputeSingleTurnSignature(run);
            if (_renderedTurnNodes.TryGetValue(rid, out var existingEl))
            {
                // 2. 未变化的历史回合 -> 完全不动
                if (_renderedTurnSignatures.TryGetValue(rid, out var oldSig) && oldSig == turnSig)
                {
                    continue;
                }

                // 3. 结构发生变化的单回合（如派单步骤/审批卡/群聊换人/异常）-> 仅替换该单个节点，绝不淡入闪烁
                int childIdx = _messagesPanel.Children.IndexOf(existingEl);
                bool stickBottom = scrollToBottom && IsMessagesNearBottom();
                var replacement = BuildRunTurnElement(run, bindLiveStream: isLast);
                if (childIdx >= 0)
                {
                    _messagesPanel.Children.RemoveAt(childIdx);
                    _messagesPanel.Children.Insert(childIdx, replacement);
                }
                else
                {
                    _messagesPanel.Children.Add(replacement);
                }
                _renderedTurnNodes[rid] = replacement;
                _renderedTurnSignatures[rid] = turnSig;
                if (stickBottom) _messagesScroll.ScrollToEnd();
            }
            else
            {
                // 4. 新追加的回合 -> 仅新卡片执行一次轻柔滑入动画
                if (_trailingEpochDivider != null)
                {
                    _messagesPanel.Children.Remove(_trailingEpochDivider);
                    _trailingEpochDivider = null;
                }
                if (idx > 0)
                {
                    int prevEp = _conversationRuns[idx - 1]["epoch"]?.GetValue<int>() ?? 0;
                    int curEp = run["epoch"]?.GetValue<int>() ?? 0;
                    if (curEp > prevEp)
                    {
                        _messagesPanel.Children.Add(CreateEpochDivider("✦ 以上为历史记录 · 新对话上下文从这里开始 ✦"));
                    }
                }
                var turnCard = BuildRunTurnElement(run, bindLiveStream: isLast);
                _messagesPanel.Children.Add(turnCard);
                _renderedTurnNodes[rid] = turnCard;
                _renderedTurnSignatures[rid] = turnSig;
                _renderedTurnOrder.Add(rid);
                if (scrollToBottom && _animatedTurnIds.Add(rid))
                {
                    UiMotion.SlideFadeIn(turnCard, fromY: 10, durationMs: 180);
                }
                if (scrollToBottom) _messagesScroll.ScrollToEnd();
            }
        }

        int lastEp = _conversationRuns[^1]["epoch"]?.GetValue<int>() ?? 0;
        if (CurrentEpoch > lastEp)
        {
            if (_trailingEpochDivider == null)
            {
                _trailingEpochDivider = CreateEpochDivider("✦ 上下文已清空 · 接下来的消息不携带上方历史 ✦");
                _messagesPanel.Children.Add(_trailingEpochDivider);
            }
        }
        else if (_trailingEpochDivider != null)
        {
            _messagesPanel.Children.Remove(_trailingEpochDivider);
            _trailingEpochDivider = null;
        }
    }

    private static string FriendlyRoleBadge(string kind, JsonObject? roleObj = null)
    {
        string mapped = kind switch
        {
            "lead" => "星际小队长",
            "companion" => "暖心好友",
            "companion2" => "脑洞大王",
            "writer" => "写作小帮手",
            "planner" => "计划达人",
            "research" => "百科侦探",
            "builder" => "动手达人",
            "verifier" => "细心考官",
            "code_forge" => "实用主义工程师",
            "data_hawk" => "理性分析顾问",
            "ops_butler" => "条理效率助理",
            "story_weaver" => "实战学习导师",
            "soul_harbor" => "接地气生活参谋",
            "chaos_spark" => "反方挑刺官",
            "group" => "多人小队",
            _ => "",
        };
        if (!string.IsNullOrEmpty(mapped)) return mapped;
        string desc = roleObj?["description"]?.GetValue<string>()?.Trim() ?? "";
        int sep = desc.IndexOfAny(new[] { '｜', '|', '·', '，' });
        if (sep > 1 && sep <= 14) return desc[..sep].Trim();
        return "星穹伙伴";
    }

    private static string[] GetPokeReplies(string kind, string displayName)
    {
        return kind switch
        {
            "code_forge" => new[]
            {
                "直接贴报错或源码，咱们按根因修，不靠猜。",
                "需要写脚本、改代码或做技术选型，给目标就行。",
                "要操作本地文件或终端时，打开左下角「电脑操控」即可。",
            },
            "data_hawk" => new[]
            {
                "把候选方案或商品丢过来，我拉张硬指标对比表，结论先行。",
                "拿不准是不是智商税？我们关掉宣传滤镜看隐性成本。",
                "长文档、合同要点或竞品调研都可以直接交给我提纯。",
            },
            "ops_butler" => new[]
            {
                "事情太杂没关系，全丢过来，我先帮你分出优先级和第一步。",
                "难开口的回复、周报或会议纪要，我顺手给你备两版措辞。",
                "出行路线、行李清单或日程排期，直接说时间和预算就行。",
            },
            "story_weaver" => new[]
            {
                "有搞不懂的概念直接问，我先用大白话和类比帮你讲透。",
                "想练英文表达、改句子或整理知识脉络，随时发我。",
                "遇到卡壳的题目或代码，把思路贴出来，我们一起找卡点。",
            },
            "soul_harbor" => new[]
            {
                "纠结今晚吃什么、周末去哪逛，还是想挑部不踩雷的剧？直接说。",
                "平时随口聊聊天、吐吐槽也行，我不讲大道理也不写汇报。",
                "懒得动手？告诉我你手头有什么食材或预算，给个省事的方案。",
            },
            "chaos_spark" => new[]
            {
                "把你的方案或想法丢过来，我站对面帮你挑挑毛病、测测漏洞。",
                "标准答案太无聊？我们看看反常识的破局路线。",
                "要准备面试拷打或汇报质询？我来当挑剔的提问官。",
            },
            _ => new[]
            {
                $"你好呀！点下面任意一张空间卡片，{displayName}马上陪你开始～",
                "有什么好奇的、想写的、想做的，直接告诉我，不用记任何复杂指令。",
                "点右上角「📞 打电话」就能像用手机一样，直接和「小伴」语音聊天。",
                "第一次打开？点最左边「🧭 玩法」看看 30 秒极简图文指南吧！",
            }
        };
    }

    private void RenderEmptyHero()
    {
        string avKind = CurrentView.StartsWith("group:") ? "group"
            : CurrentView.StartsWith("role:") ? CurrentView[5..] : "builder";
        JsonObject? activeRoleObj = CurrentView.StartsWith("role:") ? FindRole(avKind) : null;
        string cardAvatarKey = activeRoleObj?["avatar"]?.GetValue<string>() ?? avKind;

        var wrapper = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = 720,
            Margin = new Thickness(0, 14, 0, 12),
        };

        // 1. 顶部中央：2.5D 活角色多层景深空间玻璃立体卡（随指针多层错位视差歪头 + 戳一戳阻尼弹跳！）
        var charCard = new LivingCharacterCard25D(
            cardAvatarKey,
            _stageTitle.Text,
            FriendlyRoleBadge(avKind, activeRoleObj),
            width: 268,
            height: 176,
            avatarSize: 82,
            compact: false)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10),
            ToolTip = "移动鼠标感受 2.5D 景深视差，点一下还能和它互动！",
        };
        wrapper.Children.Add(charCard);

        // 轻盈通透的互动台词胶囊
        var planetBubbleText = new TextBlock
        {
            Text = $"移动鼠标感受立体视差，戳一下{_stageTitle.Text}打个招呼，或点下方卡片开始",
            FontSize = 11.8,
            Foreground = UiTheme.InkSecondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        };
        var planetBubble = new Border
        {
            Background = SpatialGlass.IslandSurface(160, 138),
            BorderBrush = SpatialGlass.GlassRimBrush(48, 14),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 5, 14, 5),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14),
            Child = planetBubbleText,
        };
        string[] funReplies = GetPokeReplies(avKind, _stageTitle.Text);
        int clickIdx = 0;
        charCard.CharacterPoked += () =>
        {
            planetBubbleText.Text = funReplies[clickIdx % funReplies.Length];
            planetBubbleText.Foreground = UiTheme.Lagoon;
            clickIdx++;
            _starfield.TriggerWarp(0.42);
            UiMotion.PopOpen(planetBubble);
        };
        wrapper.Children.Add(planetBubble);

        // 2. 温暖直白的大标题与 1 句话介绍
        wrapper.Children.Add(new TextBlock
        {
            Text = CurrentView == "machine"
                ? "电脑文件夹进阶工具"
                : CurrentView.StartsWith("group:")
                    ? $"欢迎来到「{_stageTitle.Text}」星际小队"
                    : $"嗨！我是{_stageTitle.Text}",
            FontSize = 21,
            FontWeight = FontWeights.Bold,
            Foreground = UiTheme.InkPrimary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        });
        wrapper.Children.Add(new TextBlock
        {
            Text = CurrentView == "machine"
                ? "可以直接查看或修改你选定的本机文件夹内容（适合进阶玩家）"
                : _stageSubtitle.Text,
            FontSize = 13,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 5, 0, 12),
        });

        // 2.5 角色档案胶囊条（展示专属技能标签、模型引擎，点击可展开完整人设角色卡）
        if (activeRoleObj != null)
        {
            var skillsArr = activeRoleObj["skills"]?.AsArray();
            string sysPrompt = activeRoleObj["system"]?.GetValue<string>() ?? "";
            string provId = activeRoleObj["provider"]?.GetValue<string>() ?? "";
            string modelId = activeRoleObj["model"]?.GetValue<string>() ?? "";
            if ((skillsArr != null && skillsArr.Count > 0) || sysPrompt.Length > 120)
            {
                var dossierRow = new WrapPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 14),
                };
                if (!string.IsNullOrEmpty(modelId))
                {
                    string provTag = provId == "opencode" ? "OpenCode" : provId == "acp" ? "Antigravity" : provId == "codex" ? "Codex" : provId;
                    var mBadge = UiTheme.CreateBadge($"⚡ {provTag} · {modelId}", UiTheme.SpruceSoft, UiTheme.Lagoon, UiTheme.BrushHex("#2C467A"));
                    mBadge.Margin = new Thickness(3, 2, 3, 2);
                    dossierRow.Children.Add(mBadge);
                }
                if (skillsArr != null)
                {
                    foreach (var sNode in skillsArr.Take(3))
                    {
                        string rawSkill = sNode?.GetValue<string>()?.Trim() ?? "";
                        if (string.IsNullOrEmpty(rawSkill)) continue;
                        int colon = rawSkill.IndexOfAny(new[] { '：', ':' });
                        string shortSkill = (colon > 1 && colon <= 18) ? rawSkill[..colon].Trim() : (rawSkill.Length > 14 ? rawSkill[..14] + "…" : rawSkill);
                        var sBadge = UiTheme.CreateBadge($"✦ {shortSkill}", UiTheme.CardSoft, UiTheme.InkSecondary, UiTheme.LineBorder);
                        sBadge.Margin = new Thickness(3, 2, 3, 2);
                        sBadge.ToolTip = rawSkill;
                        dossierRow.Children.Add(sBadge);
                    }
                }
                var openDossierBtn = UiTheme.CreatePillButton("📜 查看完整角色卡", quiet: true);
                openDossierBtn.Padding = new Thickness(10, 2, 10, 2);
                openDossierBtn.FontSize = 11.2;
                openDossierBtn.Foreground = UiTheme.Lagoon;
                openDossierBtn.Margin = new Thickness(4, 1, 3, 1);
                var capturedRole = activeRoleObj;
                openDossierBtn.Click += (_, _) => OpenCharacterDossierDialog(capturedRole);
                dossierRow.Children.Add(openDossierBtn);
                wrapper.Children.Add(dossierRow);
            }
        }

        // 3. 2x2 网格：4 张极简空间玻璃悬浮一键任务卡
        var missionGrid = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            Width = 656,
        };

        var missions = GetKidFriendlyMissions(avKind);
        foreach (var (icon, title, sub, fillText, accentHex, autoFocusEnd) in missions)
        {
            var cardInner = new DockPanel { Margin = new Thickness(14, 12, 14, 12) };
            var iconBox = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(140, 14, 21, 48)),
                BorderBrush = SpatialGlass.GlassRimBrush(64, 18),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = icon,
                    FontSize = 19,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            };
            DockPanel.SetDock(iconBox, Dock.Left);
            cardInner.Children.Add(iconBox);

            var txtStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txtStack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.InkPrimary,
            });
            txtStack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11.6,
                Foreground = UiTheme.InkSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            });
            cardInner.Children.Add(txtStack);

            var card3D = new Starry3DCard(cardInner, accentHex)
            {
                Margin = new Thickness(6),
            };
            string capturedFill = fillText;
            bool capturedSend = autoFocusEnd;
            card3D.MouseLeftButtonUp += async (_, _) =>
            {
                charCard.Poke();
                _starfield.TriggerWarp(0.55);
                _promptInput.Text = capturedFill;
                _promptInput.Focus();
                _promptInput.CaretIndex = _promptInput.Text.Length;
                if (capturedSend && CurrentView != "machine")
                {
                    await SendCurrentAsync();
                }
            };
            missionGrid.Children.Add(card3D);
        }
        wrapper.Children.Add(missionGrid);

        // 底部克制 Agent 快捷中枢胶囊入口
        var quickRow = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 14, 0, 0),
        };
        var extQuickBtn = UiTheme.CreatePillButton("🔌 MCP / 技能 / 知识库", lagoon: true);
        extQuickBtn.Padding = new Thickness(13, 5, 13, 5);
        extQuickBtn.Margin = new Thickness(0, 0, 8, 4);
        extQuickBtn.Click += (_, _) => OpenExtensionsCenter("mcp");

        var autoQuickBtn = UiTheme.CreatePillButton("⏰ 定时与监听自动化");
        autoQuickBtn.Padding = new Thickness(13, 5, 13, 5);
        autoQuickBtn.Margin = new Thickness(0, 0, 8, 4);
        autoQuickBtn.Click += (_, _) => OpenAutomationCenter();

        var safeQuickBtn = UiTheme.CreatePillButton("🛡️ Diff 回滚与权限策略");
        safeQuickBtn.Padding = new Thickness(13, 5, 13, 5);
        safeQuickBtn.Margin = new Thickness(0, 0, 8, 4);
        safeQuickBtn.Click += (_, _) => OpenSafetyCenter("diff");

        var browserQuickBtn = UiTheme.CreatePillButton("🌐 浏览器引擎");
        browserQuickBtn.Padding = new Thickness(13, 5, 13, 5);
        browserQuickBtn.Margin = new Thickness(0, 0, 0, 4);
        browserQuickBtn.Click += (_, _) => OpenBrowserCenter();

        quickRow.Children.Add(extQuickBtn);
        quickRow.Children.Add(autoQuickBtn);
        quickRow.Children.Add(safeQuickBtn);
        quickRow.Children.Add(browserQuickBtn);
        wrapper.Children.Add(quickRow);

        _messagesPanel.Children.Add(wrapper);
    }

    private static (string Icon, string Title, string Sub, string Fill, string Accent, bool AutoSend)[] GetKidFriendlyMissions(string kind)
    {
        return kind switch
        {
            "lead" => new[]
            {
                ("⚡", "高并发多源调研简报", "用 /research-brief + dsv4.1 并发检索并出对比表", "/research-brief 请并发调研并对比以下方向的核心方案、优缺点与风险：", "#38BDF8", false),
                ("🔍", "深度代码审查与重构", "用 /code-review 定位真实行号、漏洞与最小修复", "/code-review 请核查工作区核心代码的安全边界、并发隐患与可简化逻辑：", "#C084FC", false),
                ("🌐", "真实浏览器自动采集", "拉起 Edge/Chrome CDP 读动态网页、填表与抓数", "请使用真实浏览器工具打开目标网页，读取页面结构并帮我整理关键信息：", "#F59E0B", false),
                ("🚀", "全队协同交付复杂项目", "拆单分工、并行执行、自动留存文件 Diff 检查点", "请总管统筹拆解下面这个目标，安排合适成员分工实施并给出可验收成品：", "#7C5CFF", false),
            },
            "companion" => new[]
            {
                ("🧭", "快速理清一个决策", "帮我把利弊、关键约束和下一步排清楚", "我手头有个决策拿不准，请帮我客观拆解利弊与关键约束：", "#38BDF8", false),
                ("📄", "长文/资料快速摘要", "提纯重点结论、数字与待办，去水分", "/doc-extract 请把下面这份材料提炼成高密度要点与待办清单：", "#A78BFA", false),
                ("✍️", "高效润色沟通消息", "直接给干脆专业版与委婉稳妥版", "请帮我把下面这段沟通内容润色得清晰得体：", "#F59E0B", false),
                ("⏰", "规划后台自动化流程", "梳理哪些重复工作适合做成定时/监听任务", "我想把下面这类重复工作自动化，请帮我设计触发条件与 Agent 执行指令：", "#C084FC", false),
            },
            "companion2" => new[]
            {
                ("💡", "产品功能与破局脑暴", "跳出常规套路，输出 3 个可落地切入点", "请围绕下面这个业务/产品目标，给 3 个差异化且可落地的破局方案：", "#C084FC", false),
                ("🧪", "反常识方案压测", "从反方挑刺，提前发现盲区与隐性成本", "请先站到反方立场，帮我找出下面这个想法最大的 3 个漏洞：", "#38BDF8", false),
                ("🎯", "命名与定位提炼", "生成干净克制、有辨识度的产品与功能命名", "帮我想 6 个专业有辨识度的名称与一句话定位，场景是：", "#F59E0B", false),
                ("🗂️", "原型结构与交互流程", "快速输出核心页面架构与状态流转图", "请帮我梳理下面这个工具的核心页面结构、交互状态与最小 MVP 范围：", "#7C5CFF", false),
            },
            "writer" => new[]
            {
                ("📝", "技术方案 / PRD 起草", "背景、目标、架构、边界与验收标准一次成型", "请帮我起草一份结构清晰的技术方案/需求文档，主题是：", "#F59E0B", false),
                ("🪄", "深度精简与润色改写", "去套话、强逻辑，保留原意并标注关键修改", "请把下面这段文稿改得更精准克制、信息密度更高：", "#C084FC", false),
                ("📊", "周报与汇报提纲整理", "按成果、指标、风险与下周计划结构化输出", "/daily-digest 请把下面这些零散工作记录整理成结论先行的周报/汇报：", "#38BDF8", false),
                ("📋", "文档关键字段抽取", "从合同/文档提取条款、日期、金额与风险项", "/doc-extract 请从下面材料中按表格抽取核心字段与异常风险项：", "#7C5CFF", false),
            },
            "builder" => new[]
            {
                ("🐞", "根因定位与最小修复", "用 /bug-hunt 核对源码与堆栈，附可回滚 Diff", "/bug-hunt 请排查下面这个报错/异常的根因，给最小补丁与验证命令：", "#F472B6", false),
                ("⚙️", "编写自动化脚本工具", "Python / PowerShell 批处理、数据清洗或 CLI", "请帮我写一个零冗余、直接可运行的自动化脚本，需求如下：", "#38BDF8", false),
                ("🏗️", "功能模块实现与单测", "先看现有代码结构再动手，改完自动跑测试", "请在当前工作区帮我实现下面这个功能并补齐回归单元测试：", "#7C5CFF", false),
                ("🧹", "架构重构与性能优化", "识别瓶颈、消除重复逻辑并保持行为兼容", "/code-review 请分析下面模块的性能/维护瓶颈并给出分步重构方案：", "#F59E0B", false),
            },
            "research" => new[]
            {
                ("🔎", "多源技术与竞品调研", "联网核实一手资料，区分事实与待验证项", "/research-brief 请调研下面这个技术/产品领域的主流方案与真实优劣：", "#38BDF8", false),
                ("⚖️", "多方案硬指标对比表", "从成本、性能、复杂度与可维护性拉表对比", "请客观对比下面几个技术/产品选项，给出硬指标对比表与选型建议：", "#C084FC", false),
                ("📚", "检索本地知识库资料", "基于 SQLite FTS5 从本地文档库精准召回出处", "请先检索本地知识库（@kb:）并结合原文出处回答以下问题：", "#F59E0B", false),
                ("🌐", "浏览器深度抓取分析", "打开动态渲染网页读取正文与结构化信息", "请用真实浏览器打开以下网址，提取关键数据并生成结构化摘要：", "#7C5CFF", false),
            },
            "planner" => new[]
            {
                ("🪜", "复杂项目分阶段拆解", "拆成可验证里程碑、依赖关系与最小闭环", "请把下面这个复杂目标拆解为清晰的阶段路线图与每步验收标准：", "#38BDF8", false),
                ("📋", "需求边界与风险清单", "梳理前置条件、隐性依赖与降级预案", "请帮我梳理下面这项工作的范围边界、主要风险和应对预案：", "#F59E0B", false),
                ("⚡", "可并行任务切片设计", "规划适合交给 dsv4.1 并发子代理的子任务清单", "我想高效并行推进以下目标，请把它拆成彼此独立的并行任务清单：", "#C084FC", false),
                ("🗓️", "优先级排期与行动表", "按投入产出比排序，明确第一步开工动作", "我手头有这些待办事项，请按优先级和依赖关系排成清晰执行表：", "#7C5CFF", false),
            },
            "verifier" => new[]
            {
                ("🔍", "逐行审查代码与改动", "查逻辑漏洞、安全隐患、竞态与边界条件", "/code-review 请严格审查下面这段代码或当前工作区改动：", "#38BDF8", false),
                ("✅", "验收清单与回归核对", "对照需求逐条核验完成度与遗漏项", "请对照以下验收标准，逐条核对当前交付物是否有遗漏或矛盾：", "#7C5CFF", false),
                ("🧪", "设计边界与异常测试用例", "覆盖空值、并发、超时、越权与异常恢复", "请针对下面这个模块设计一份覆盖边界和异常路径的测试用例清单：", "#F59E0B", false),
                ("🛡️", "方案压力测试与挑刺", "专门暴露隐含前提错误和上线后高危坑点", "请严格审计下面这份架构/执行方案，列出最容易翻车的 5 个隐患：", "#C084FC", false),
            },
            "code_forge" => new[]
            {
                ("🐞", "贴报错直接定位根因", "分析堆栈与源码，给最小补丁与验证命令", "帮我定位下面这段代码/报错的根因，并给出最小可回退的修复方案：", "#F59E0B", false),
                ("⚙️", "写一个实用自动化脚本", "Python / PowerShell 批处理、解析或提效工具", "帮我写一个直接可运行的自动化脚本，具体需求是：", "#38BDF8", false),
                ("🧹", "审查与精简现有代码", "砍掉冗余逻辑、查并发隐患与边界 Bug", "帮我审查下面这段代码，指出潜在 Bug 和冗余设计，并给精简版：", "#7C5CFF", false),
                ("🏗️", "务实评估技术选型", "对比复杂度与维护成本，给最简落地方案", "我要做下面这个功能/项目，帮我评估下最简单稳妥的技术选型和避坑点：", "#C084FC", false),
            },
            "data_hawk" => new[]
            {
                ("⚖️", "购物/工具多维避坑对比", "挤干宣传水分，按硬指标和隐性成本排序", "我在下面几个选项里纠结，请结论先行拉一张硬指标对比表并说明各自硬伤：", "#38BDF8", false),
                ("📊", "长文档与资料要点提纯", "拆出核心结论、关键数字和风险项", "请把下面这份材料提炼成「核心结论 + 关键数据 + 待核实风险」简报：", "#818CF8", false),
                ("🎯", "梳理汇报 / PPT 结构", "把零散素材整理成逻辑严密的论证大纲", "帮我把下面这些零散想法整理成逻辑清晰、结论先行的汇报大纲：", "#F59E0B", false),
                ("🕵️", "产品与商业模式拆解", "对比竞品优劣、变现逻辑与真实壁垒", "帮我客观拆解一下这个方向/产品的竞品格局、商业逻辑与主要风险：", "#C084FC", false),
            },
            "ops_butler" => new[]
            {
                ("💌", "润色难开口的沟通回复", "并列给出委婉稳妥版和干脆高效版", "帮我润色下面这段消息/邮件，既把意思说到位又得体，背景情况是：", "#A5B4FC", false),
                ("🗓️", "把杂乱事务排成清单", "按优先级排序，拆出 15 分钟可开工第一步", "我手头堆了不少事，帮我按轻重缓急排成清晰的执行清单和第一步：", "#38BDF8", false),
                ("✈️", "规划出行路线与清单", "结合预算、节奏和备选预案，少踩坑不赶场", "帮我规划一趟节奏舒服的行程方案和必带物品清单，目的地和天数是：", "#F59E0B", false),
                ("📝", "会议纪要与周报整理", "自动提炼结论、待办人、节点与风险", "帮我把下面这段零散记录整理成清爽的会议纪要与下一步待办：", "#F472B6", false),
            },
            "story_weaver" => new[]
            {
                ("💡", "用大白话讲透难懂概念", "先给生活类比和底层逻辑，再配准确术语", "请先用通俗的类比，再结合准确概念，帮我彻底讲明白：", "#C084FC", false),
                ("🌐", "地道外语精改与陪练", "指出中式表达问题并给母语常用替换句", "帮我把下面这段英文/外语改得更自然地道，并顺便讲讲改了哪里：", "#38BDF8", false),
                ("🗺️", "搭一份学习路线图", "分阶段排好核心知识点、实战练习和自测题", "我想系统入门下面这个领域，请帮我做一份不走弯路的实战学习路线：", "#F59E0B", false),
                ("🧩", "对照我的理解找盲区", "帮我核对概念是否理解偏了，给针对性例子", "以下是我对这个概念的理解，请帮我看看哪里对、哪里有误区：", "#F472B6", false),
            },
            "soul_harbor" => new[]
            {
                ("🍜", "今晚吃什么 / 快手菜谱", "按口味、预算和懒得动程度给实在推荐", "帮我决定今晚吃什么（或者给个 15 分钟快手菜），我现在的口味和条件是：", "#FB923C", false),
                ("🎬", "按心情挑一部不踩雷的剧", "拒绝敷衍热榜，精准匹配当下想看的类型", "我想放松看部耐看的电影或剧，最近喜欢的风格和雷区是：", "#C084FC", false),
                ("🛋️", "随口聊聊今天的烦心事", "正常聊天接话，不灌鸡汤也不说教", "今天遇到件挺让人郁闷的事，随便找你唠两句：", "#F472B6", false),
                ("🧭", "低成本周末放松方案", "结合天气和精力，给几个舒服好落地的点子", "周末不想太累但也不想纯刷手机，帮我想 3 个轻松舒服的安排：", "#FBBF24", false),
            },
            "chaos_spark" => new[]
            {
                ("🥊", "给我的方案做反方压测", "专找隐含假设、逻辑漏洞和落地死穴", "请站到反方立场，帮我把下面这个方案的漏洞和最容易翻车的地方全挑出来：", "#F472B6", false),
                ("🔀", "跳出套路找反常识思路", "避开平庸答案，给 2~3 个意想不到的切入点", "这个思路我觉得太常规了，帮我想 3 个反常识但有道理的破局办法：", "#38BDF8", false),
                ("🎤", "模拟面试 / 汇报尖锐追问", "提前被拷打一遍，顺手把弱点论据补强", "请扮演挑剔的面试官/评审，针对下面这段内容提出 5 个最难回答的追问：", "#7C5CFF", false),
                ("📝", "一针见血锐评文案/简历", "直指废话与空洞点，给出硬核改写方向", "别客气，帮我直接锐评下面这段文案/简历里最空洞、最容易被刷掉的地方：", "#F59E0B", false),
            },
            "group" => new[]
            {
                ("🎉", "大家轮流打个招呼", "看看群里每位小伙伴各自的绝活", "大家好！请群里的每位伙伴用一句话介绍一下自己最拿手的本领吧！", "#38BDF8", false),
                ("💡", "一起头脑风暴点子", "每人从不同角度提出一个好主意", "大家一起来头脑风暴，每人给我想一个不同的创意：", "#C084FC", false),
                ("🎭", "演一场星际小剧场", "群里小伙伴轮流接力演一段趣事", "我们来演一场搞笑的太空飞船小剧场吧，每个人按顺序接一句台词！", "#F472B6", false),
                ("📋", "齐心完成一个小目标", "群里各位伙伴互相配合出方案", "请大家齐心协力帮我搞定这个小目标：", "#F59E0B", false),
            },
            _ => new[]
            {
                ("👋", "打个招呼认识一下", "看看这位小伙伴最擅长帮你做什么", "你好呀！介绍一下你最拿手帮我做什么吧！", "#38BDF8", false),
                ("✨", "帮我理清一个想法", "把零碎念头变成清晰行动步骤", "我有个想法还没理顺，帮我一起梳理一下：", "#7C5CFF", false),
                ("📚", "讲懂一个新概念", "用轻松易懂的大白话举例说明", "用轻松好懂的例子给我讲讲这个概念：", "#F59E0B", false),
                ("🎨", "一起做个小创作", "脑暴灵感并一步步写出来", "我们一起来创作一个小作品吧，主题是：", "#C084FC", false),
            }
        };
    }

    private static UIElement CreateEpochDivider(string label)
    {
        return new Border
        {
            Background = UiTheme.SpruceSoft,
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 5, 14, 5),
            Margin = new Thickness(0, 10, 0, 14),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock { Text = label, FontSize = 11.5, Foreground = UiTheme.Lagoon },
        };
    }

    private FrameworkElement BuildRunTurnElement(JsonObject run, bool bindLiveStream = false)
    {
        var container = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        string runId = run["id"]?.GetValue<string>() ?? "";
        string prompt = run["prompt"]?.GetValue<string>() ?? "";
        string status = run["status"]?.GetValue<string>() ?? "running";
        string mode = run["mode"]?.GetValue<string>() ?? "chat";
        string result = run["result"]?.GetValue<string>() ?? "";
        string error = run["error"]?.GetValue<string>() ?? "";
        string execHost = run["execution_host"]?.GetValue<string>() ?? "";
        string execLabel = run["execution_label"]?.GetValue<string>() ?? "";
        var events = run["events"]?.AsArray() ?? new JsonArray();

        // 1. User Nebula Gradient Bubble (Right-Aligned, with Multimodal Attachments)
        var userBubbleContent = new StackPanel();
        if (run["attachments"] is JsonArray runAtts && runAtts.Count > 0)
        {
            var imgWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var docWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            foreach (var attNode in runAtts.OfType<JsonObject>())
            {
                string attId = attNode["id"]?.GetValue<string>() ?? "";
                string attName = attNode["name"]?.GetValue<string>() ?? "附件";
                string attKind = attNode["kind"]?.GetValue<string>() ?? "text";
                string attSize = attNode["size_label"]?.GetValue<string>() ?? "";
                if (attKind == "image" && !string.IsNullOrEmpty(attId))
                {
                    var imgFrame = new Border
                    {
                        Width = 176,
                        Height = 122,
                        CornerRadius = new CornerRadius(12),
                        Background = new SolidColorBrush(Color.FromArgb(72, 8, 12, 27)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(115, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        Margin = new Thickness(0, 0, 7, 4),
                        VerticalAlignment = VerticalAlignment.Top,
                        Cursor = Cursors.Hand,
                        ToolTip = $"{attName}（点我查看大图）",
                    };
                    if (_attachmentImageCache.TryGetValue(attId, out var cachedBmp))
                    {
                        imgFrame.Background = new ImageBrush(cachedBmp) { Stretch = Stretch.UniformToFill };
                    }
                    else
                    {
                        _ = LoadAttachmentImageToBorderAsync(attId, imgFrame);
                    }
                    imgFrame.MouseLeftButtonUp += async (_, _) =>
                    {
                        var bmp = await LoadAttachmentImageToBorderAsync(attId, imgFrame);
                        if (bmp != null)
                        {
                            _attachmentBytesCache.TryGetValue(attId, out var raw);
                            ShowModalWithDepth(new ImagePreviewDialog(this, attName, attSize, bmp, raw));
                        }
                    };
                    imgWrap.Children.Add(imgFrame);
                }
                else
                {
                    var fileChip = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(95, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(9, 4, 9, 4),
                        Margin = new Thickness(0, 0, 6, 4),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = $"📄 {attName}" + (string.IsNullOrEmpty(attSize) ? "" : $" · {attSize}"),
                            FontSize = 11.8,
                            Foreground = Brushes.White,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            MaxWidth = 280,
                        },
                    };
                    docWrap.Children.Add(fileChip);
                }
            }
            if (imgWrap.Children.Count > 0) userBubbleContent.Children.Add(imgWrap);
            if (docWrap.Children.Count > 0) userBubbleContent.Children.Add(docWrap);
        }
        userBubbleContent.Children.Add(new TextBlock
        {
            Text = prompt,
            FontSize = 13.6,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
        });

        var userBubble = new Border
        {
            Background = UiTheme.NebulaGradient,
            CornerRadius = new CornerRadius(16, 16, 4, 16),
            Padding = new Thickness(15, 10, 15, 10),
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = 620,
            Margin = new Thickness(60, 0, 0, 4),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.32, Color = Color.FromRgb(91, 76, 245) },
            Child = userBubbleContent,
        };
        container.Children.Add(userBubble);

        // User Bubble Subtle Ghost Micro-Actions (Copy + Edit & Resend)
        var userActs = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 2, 8),
        };
        userActs.Children.Add(CreateCopyActionChip("复制", prompt));
        if (CurrentView != "machine" && !string.IsNullOrWhiteSpace(prompt))
        {
            var editChip = CreateMicroActionChip("edit", "编辑重发", "把这条消息放回输入框，改几个字立刻重发", () =>
            {
                _promptInput.Text = prompt;
                _promptInput.CaretIndex = prompt.Length;
                _promptInput.Focus();
            });
            editChip.Margin = new Thickness(4, 0, 0, 0);
            userActs.Children.Add(editChip);
        }
        container.Children.Add(userActs);

        // 2. Waiting-for-PC Starlight Gold Card
        if (status == "waiting_pc")
        {
            string reason = events.OfType<JsonObject>()
                .FirstOrDefault(e => e["phase"]?.GetValue<string>() == "waiting_pc")?["text"]?.GetValue<string>()
                ?? "此任务需要访问电脑本地文件、桌面软件或本机登录账号。";
            var waitCard = new Border
            {
                Background = UiTheme.AmberSoft,
                BorderBrush = UiTheme.AmberBorder,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 50, 6),
            };
            var ws = new StackPanel();
            ws.Children.Add(new TextBlock
            {
                Text = "⏳ 等待电脑上线",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.AmberText,
            });
            ws.Children.Add(new TextBlock
            {
                Text = reason,
                FontSize = 12.5,
                Foreground = UiTheme.InkPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 4),
            });
            ws.Children.Add(new TextBlock
            {
                Text = "电脑恢复在线后将按原角色配置自动执行，且同一任务严格只执行一次。",
                FontSize = 11.5,
                Foreground = UiTheme.InkSecondary,
            });
            waitCard.Child = ws;
            container.Children.Add(waitCard);
            return container;
        }

        // 3. Squad Progress Tracker (for Dispatch / Swarm)
        bool isDelegated = mode is "dispatch" or "swarm" || events.OfType<JsonObject>().Any(e => e["phase"]?.GetValue<string>() is "assign" or "work");
        if (isDelegated)
        {
            var tracker = new Border
            {
                Background = UiTheme.CardSoft,
                BorderBrush = UiTheme.LineBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(44, 0, 40, 8),
            };
            var trWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            trWrap.Children.Add(UiTheme.CreateBadge(
                status == "running" ? "✦ 小队协作中" : "✦ 小队已完成",
                UiTheme.TerracottaSoft, UiTheme.Terracotta));
            if (!string.IsNullOrEmpty(execLabel))
            {
                var provBadge = CreateProvenanceBadge(execHost, execLabel);
                provBadge.Margin = new Thickness(8, 0, 0, 0);
                trWrap.Children.Add(provBadge);
            }
            tracker.Child = trWrap;
            container.Children.Add(tracker);

            // Render Specialist Work / Assign Cards
            foreach (var ev in events.OfType<JsonObject>())
            {
                string phase = ev["phase"]?.GetValue<string>() ?? "";
                if (phase is not ("assign" or "work" or "revision" or "verify")) continue;
                string erole = ev["role"]?.GetValue<string>() ?? "lead";
                string etext = ev["text"]?.GetValue<string>() ?? "";
                string rName = FindRole(erole)?["name"]?.GetValue<string>() ?? erole;

                var stepCard = new Border
                {
                    Background = phase == "assign" ? UiTheme.TerracottaSoft : UiTheme.CardWhite,
                    BorderBrush = phase == "assign" ? UiTheme.BrushHex("#583E8C") : UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(44, 0, 40, 8),
                };
                var sp = new StackPanel();
                var h = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
                h.Children.Add(new AvatarControl(erole, 22) { Margin = new Thickness(0, 0, 7, 0) });
                h.Children.Add(new TextBlock { Text = rName, FontWeight = FontWeights.Bold, FontSize = 12.5, Foreground = UiTheme.InkPrimary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
                h.Children.Add(UiTheme.CreateBadge(phase == "assign" ? "派单" : phase == "verify" ? "核验" : "交付", UiTheme.SpruceSoft, UiTheme.Lagoon));
                sp.Children.Add(h);
                string stepPreview = etext.Length > 420 && phase == "work" ? etext[..420] + "…" : etext;
                sp.Children.Add(UiTheme.CreateMarkdownElement(stepPreview, UiTheme.InkPrimary, 13.0));
                stepCard.Child = sp;
                container.Children.Add(stepCard);
            }
        }

        // 4. Multi-Speaker Group Chat Bubbles (Each Member = Separate Avatar + Card + Model Badge!)
        if (mode == "group")
        {
            var groupBubbles = ExtractGroupSpeakerBubbles(run, events, status, result, error);
            string runIdForVerify = run["id"]?.GetValue<string>() ?? "";

            for (int gi = 0; gi < groupBubbles.Count; gi++)
            {
                var gb = groupBubbles[gi];
                var memberRow = new DockPanel { Margin = new Thickness(0, 0, 36, gi == groupBubbles.Count - 1 ? 4 : 10) };
                var memberAv = new AvatarControl(gb.AvatarKey, 34)
                {
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 10, 0),
                };
                DockPanel.SetDock(memberAv, Dock.Left);
                memberRow.Children.Add(memberAv);

                var memberCard = new Border
                {
                    Background = UiTheme.CardWhite,
                    BorderBrush = gb.IsError ? UiTheme.BrushHex("#882947") : UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4, 16, 16, 16),
                    Padding = new Thickness(15, 11, 15, 11),
                };
                var memberStack = new StackPanel();

                var memberMeta = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 6) };
                var roleBadge = CreateRoleProvenanceBadge(run, gb.RoleId);
                if (roleBadge != null)
                {
                    DockPanel.SetDock(roleBadge, Dock.Right);
                    memberMeta.Children.Add(roleBadge);
                }
                memberMeta.Children.Add(new TextBlock
                {
                    Text = gb.RoleName,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = UiTheme.InkSecondary,
                    VerticalAlignment = VerticalAlignment.Center,
                });

                bool bindGroupMemberStream = bindLiveStream && status == "running" && gi == groupBubbles.Count - 1 && gb.IsLive;
                if (bindGroupMemberStream)
                {
                    var liveBadge = UiTheme.CreateBadge("✦ 实时输出中", UiTheme.LagoonSoft, UiTheme.Lagoon);
                    liveBadge.Margin = new Thickness(8, 0, 0, 0);
                    liveBadge.Visibility = Visibility.Collapsed;
                    memberMeta.Children.Add(liveBadge);
                    memberStack.Children.Add(memberMeta);

                    var bodyHost = new StackPanel();
                    var streamTb = new TextBlock
                    {
                        FontFamily = UiTheme.BodyFont,
                        FontSize = 13.5,
                        Foreground = UiTheme.InkSecondary,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = Math.Round(13.5 * 1.55),
                        Text = "✦ 正在思考与输入…",
                    };
                    bodyHost.Children.Add(streamTb);
                    memberStack.Children.Add(bodyHost);

                    StopActiveTypewriter();
                    _streamRunId = runId;
                    _streamMode = "group";
                    _streamGroupRoleId = gb.RoleId;
                    _streamGroupSpokenCount = CountGroupSpokenEvents(events);
                    _streamCardStack = memberStack;
                    _streamBodyHost = bodyHost;
                    _streamTextBlock = streamTb;
                    _streamLiveBadge = liveBadge;
                    _streamTargetText = gb.IsPlaceholder ? "" : gb.Body;
                    _streamShownLen = 0;
                    _streamCharBudget = 0;
                    _streamFinalizing = false;
                    _streamPendingFinalRun = null;
                    if (!string.IsNullOrEmpty(_streamTargetText))
                    {
                        _typewriterTimer.Start();
                    }
                }
                else
                {
                    memberStack.Children.Add(memberMeta);
                    memberStack.Children.Add(UiTheme.CreateMarkdownElement(
                        gb.Body,
                        gb.IsError ? UiTheme.DangerText : UiTheme.InkPrimary,
                        13.5));
                }

                if (!string.IsNullOrWhiteSpace(gb.Body) && status != "running")
                {
                    var mActs = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                    if (!gb.IsError)
                    {
                        mActs.Children.Add(CreateCopyActionChip("复制", gb.Body));
                    }
                    if (gi == groupBubbles.Count - 1)
                    {
                        var regenBtn = CreateMicroActionChip("refresh", gb.IsError ? "重试本轮" : "重答本轮", "让群里伙伴按原上下文重新回答一次", () => _ = RegenerateRunAsync(run));
                        regenBtn.Margin = new Thickness(gb.IsError ? 0 : 4, 0, 0, 0);
                        mActs.Children.Add(regenBtn);
                    }
                    if (mActs.Children.Count > 0) memberStack.Children.Add(mActs);
                }

                if (gb.NeedsVerify)
                {
                    var verifyBtn = UiTheme.CreatePillButton("打开 Google 账号验证页");
                    verifyBtn.HorizontalAlignment = HorizontalAlignment.Left;
                    verifyBtn.Margin = new Thickness(0, 8, 0, 0);
                    verifyBtn.Click += async (_, _) =>
                    {
                        try { await Engine.PostAsync("/api/desktop", new JsonObject { ["action"] = "google_verify", ["run_id"] = runIdForVerify }); }
                        catch (Exception ex) { ShowNotice(ex.Message); }
                    };
                    memberStack.Children.Add(verifyBtn);
                }

                memberCard.Child = memberStack;
                memberRow.Children.Add(memberCard);
                container.Children.Add(memberRow);
            }

            if (events.Count > 2)
            {
                var traceEl = CreateStarryStepTrace(events);
                traceEl.Margin = new Thickness(44, 2, 36, 2);
                container.Children.Add(traceEl);
            }
        }
        else
        {
            // 4b. Single Primary Assistant Reply / Summary Card
            string primaryRole = (run["roles"]?.AsArray()?.FirstOrDefault()?.GetValue<string>()) ?? "lead";
            var primaryRoleObj = FindRole(primaryRole);
            string primaryName = primaryRoleObj?["name"]?.GetValue<string>() ?? primaryRole;
            string primaryAvatar = primaryRoleObj?["avatar"]?.GetValue<string>() ?? primaryRole;

            if (!string.IsNullOrEmpty(result) || status == "running" || !string.IsNullOrEmpty(error))
            {
                var replyRow = new DockPanel { Margin = new Thickness(0, 0, 36, 4) };
                var av = new AvatarControl(primaryAvatar, 34) { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 10, 0) };
                DockPanel.SetDock(av, Dock.Left);
                replyRow.Children.Add(av);

                bool isErrCard = !string.IsNullOrEmpty(error);
                var card = new Border
                {
                    Background = isErrCard ? UiTheme.BrushHex("#F21E1222") : UiTheme.CardWhite,
                    BorderBrush = isErrCard ? UiTheme.BrushHex("#6E2842") : UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4, 16, 16, 16),
                    Padding = new Thickness(16, 12, 16, 12),
                };
                var cardStack = new StackPanel();

                var metaRow = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 7) };
                var provHost = new Border { VerticalAlignment = VerticalAlignment.Center };
                var badge = CreateRoleProvenanceBadge(run, primaryRole);
                if (badge != null) provHost.Child = badge;
                DockPanel.SetDock(provHost, Dock.Right);
                metaRow.Children.Add(provHost);
                metaRow.Children.Add(new TextBlock
                {
                    Text = primaryName,
                    FontSize = 12.6,
                    FontWeight = FontWeights.Bold,
                    Foreground = UiTheme.InkSecondary,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                if (isErrCard)
                {
                    var errBadge = new Border
                    {
                        Background = UiTheme.BrushHex("#381626"),
                        BorderBrush = UiTheme.BrushHex("#802C49"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(7, 1.5, 7, 1.5),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = UiTheme.CreateIconText("alert", "执行中断", UiTheme.DangerText, UiTheme.DangerText, 10.5, 10.6, FontWeights.SemiBold),
                    };
                    metaRow.Children.Add(errBadge);
                }

                bool hasSpecialCta = events.OfType<JsonObject>().Any(e => e["phase"]?.GetValue<string>() is "group_created" or "verification_required");
                bool isJustSentFastDone = status is "done" or "partial"
                    && !string.IsNullOrEmpty(runId)
                    && runId == _justSentRunId
                    && !string.IsNullOrWhiteSpace(result);
                bool canBindSingleStream = bindLiveStream
                    && !isDelegated
                    && string.IsNullOrEmpty(error)
                    && run["approval"] == null
                    && !hasSpecialCta
                    && ((status == "running" && string.IsNullOrEmpty(result)) || isJustSentFastDone);

                if (canBindSingleStream)
                {
                    if (runId == _justSentRunId) _justSentRunId = null;
                    var liveBadge = UiTheme.CreateBadge("✦ 实时输出中", UiTheme.LagoonSoft, UiTheme.Lagoon);
                    liveBadge.Margin = new Thickness(8, 0, 0, 0);
                    liveBadge.Visibility = Visibility.Collapsed;
                    metaRow.Children.Add(liveBadge);
                    cardStack.Children.Add(metaRow);

                    var bodyHost = new StackPanel();
                    var streamTb = new TextBlock
                    {
                        FontFamily = UiTheme.BodyFont,
                        FontSize = 13.5,
                        Foreground = UiTheme.InkSecondary,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = Math.Round(13.5 * 1.55),
                        Text = "✦ 正在星穹轨道中推演与处理…",
                    };
                    bodyHost.Children.Add(streamTb);
                    cardStack.Children.Add(bodyHost);

                    StopActiveTypewriter();
                    _streamRunId = runId;
                    _streamMode = "single";
                    _streamPrimaryRoleId = primaryRole;
                    _streamCardStack = cardStack;
                    _streamBodyHost = bodyHost;
                    _streamTextBlock = streamTb;
                    _streamLiveBadge = liveBadge;
                    _streamProvenanceHost = provHost;
                    _streamShownLen = 0;
                    _streamCharBudget = 0;
                    if (isJustSentFastDone)
                    {
                        _streamTargetText = result;
                        _streamFinalizing = true;
                        _streamPendingFinalRun = run;
                    }
                    else
                    {
                        _streamTargetText = ExtractSingleLiveText(run);
                        _streamFinalizing = false;
                        _streamPendingFinalRun = null;
                    }
                    if (!string.IsNullOrEmpty(_streamTargetText))
                    {
                        _typewriterTimer.Start();
                    }
                }
                else
                {
                    cardStack.Children.Add(metaRow);

                    // 非绑定流式（历史记录 / 派单总结 / 异常 / 审批中）直接渲染完整 Markdown
                    string bodyText = !string.IsNullOrEmpty(error) ? error : result;
                    bool isLiveStreaming = false;
                    if (status == "running" && string.IsNullOrEmpty(bodyText))
                    {
                        string liveTxt = ExtractSingleLiveText(run);
                        if (!string.IsNullOrWhiteSpace(liveTxt))
                        {
                            bodyText = liveTxt;
                            isLiveStreaming = true;
                        }
                        else
                        {
                            bodyText = "✦ 正在星穹轨道中推演与处理…";
                        }
                    }
                    if (isLiveStreaming)
                    {
                        var liveBadge = UiTheme.CreateBadge("✦ 实时输出中", UiTheme.LagoonSoft, UiTheme.Lagoon);
                        liveBadge.Margin = new Thickness(8, 0, 0, 0);
                        metaRow.Children.Add(liveBadge);
                    }

                    cardStack.Children.Add(UiTheme.CreateMarkdownElement(
                        isLiveStreaming ? bodyText + " ▍" : bodyText,
                        !string.IsNullOrEmpty(error) ? UiTheme.DangerText : UiTheme.InkPrimary,
                        13.5));

                    // Action CTAs: Copy (仅成功回复展示，绝不为报错卡片显示“复制回复”) / Retry / Enable Computer Use / Deliverable
                    var ctaRow = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
                    if (status != "running" && string.IsNullOrEmpty(error) && !string.IsNullOrWhiteSpace(bodyText))
                    {
                        var copyReplyChip = CreateCopyActionChip("复制回复", bodyText);
                        copyReplyChip.Margin = new Thickness(0, 0, 4, 0);
                        ctaRow.Children.Add(copyReplyChip);
                    }
                    if (status != "running" && CurrentView != "machine" && !string.IsNullOrWhiteSpace(prompt))
                    {
                        if (!string.IsNullOrEmpty(error) && error.Contains("电脑操控") && !_computerUseEnabled)
                        {
                            var enableCuRetry = UiTheme.CreatePillButton("", primary: true);
                            enableCuRetry.Content = UiTheme.CreateIconText("monitor", "开启电脑操控并重试", Brushes.White, Brushes.White, 12, 11.6, FontWeights.SemiBold);
                            enableCuRetry.Padding = new Thickness(11, 4.5, 11, 4.5);
                            enableCuRetry.Margin = new Thickness(0, 0, 6, 0);
                            enableCuRetry.Click += async (_, _) =>
                            {
                                _computerUseEnabled = true;
                                UpdateScopeUi();
                                await RegenerateRunAsync(run);
                            };
                            ctaRow.Children.Add(enableCuRetry);
                        }
                        var regenChip = CreateMicroActionChip("refresh", string.IsNullOrEmpty(error) ? "重新回答" : "重试本轮", "用相同问题和上下文再试一次", () => _ = RegenerateRunAsync(run));
                        regenChip.Margin = new Thickness(0, 0, 6, 0);
                        ctaRow.Children.Add(regenChip);
                    }
                    if (isDelegated && status is "done" or "partial")
                    {
                        var viewDocBtn = UiTheme.CreatePillButton("查看交付成稿 →", lagoon: true);
                        viewDocBtn.Margin = new Thickness(0, 0, 8, 0);
                        viewDocBtn.Click += (_, _) =>
                        {
                            _detailRun = run;
                            _drawerShowResult = true;
                            SetDrawer("details");
                        };
                        ctaRow.Children.Add(viewDocBtn);
                    }

                    var grpCreated = events.OfType<JsonObject>().FirstOrDefault(e => e["phase"]?.GetValue<string>() == "group_created");
                    if (grpCreated != null)
                    {
                        try
                        {
                            var gSpec = JsonNode.Parse(grpCreated["text"]?.GetValue<string>() ?? "{}")?.AsObject();
                            string? gid = gSpec?["id"]?.GetValue<string>();
                            string gTitle = gSpec?["name"]?.GetValue<string>() ?? "新群聊";
                            if (!string.IsNullOrEmpty(gid))
                            {
                                var enterBtn = UiTheme.CreatePillButton($"进入「{gTitle}」群聊 →", primary: true);
                                enterBtn.Click += async (_, _) =>
                                {
                                    await RefreshSidebarAsync();
                                    await OpenConversationAsync("group:" + gid);
                                };
                                ctaRow.Children.Add(enterBtn);
                            }
                        }
                        catch { }
                    }

                    bool needsVerify = events.OfType<JsonObject>().Any(e => e["phase"]?.GetValue<string>() == "verification_required");
                    if (needsVerify)
                    {
                        string rid = run["id"]?.GetValue<string>() ?? "";
                        var verifyBtn = UiTheme.CreatePillButton("打开 Google 账号验证页");
                        verifyBtn.Click += async (_, _) =>
                        {
                            try { await Engine.PostAsync("/api/desktop", new JsonObject { ["action"] = "google_verify", ["run_id"] = rid }); }
                            catch (Exception ex) { ShowNotice(ex.Message); }
                        };
                        ctaRow.Children.Add(verifyBtn);
                    }

                    if (ctaRow.Children.Count > 0) cardStack.Children.Add(ctaRow);

                    if (events.Count > 2)
                    {
                        var traceEl = CreateStarryStepTrace(events);
                        traceEl.Margin = new Thickness(0, 8, 0, 0);
                        cardStack.Children.Add(traceEl);
                    }
                }

                card.Child = cardStack;
                replyRow.Children.Add(card);
                container.Children.Add(replyRow);
            }
        }

        // 5. Inline Native Approval Card (if awaiting local tool or Computer Use approval!)
        if (run["approval"] is JsonObject approval)
        {
            string appId = approval["id"]?.GetValue<string>() ?? "";
            string label = approval["label"]?.GetValue<string>() ?? "本机操作申请";
            string target = approval["target"]?.GetValue<string>() ?? "";
            string preview = approval["preview"]?.GetValue<string>() ?? approval["detail"]?.GetValue<string>() ?? "";

            var appCard = new Border
            {
                Background = UiTheme.AmberSoft,
                BorderBrush = UiTheme.AmberBorder,
                BorderThickness = new Thickness(1.3),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(44, 6, 36, 4),
            };
            var ast = new StackPanel();
            ast.Children.Add(new TextBlock { Text = $"🔒 待你批准电脑操作：{label}", FontWeight = FontWeights.Bold, FontSize = 13.5, Foreground = UiTheme.AmberText });
            if (!string.IsNullOrEmpty(target))
            {
                ast.Children.Add(new TextBlock { Text = $"目标：{target}", FontSize = 12, Foreground = UiTheme.InkPrimary, Margin = new Thickness(0, 4, 0, 4) });
            }
            if (!string.IsNullOrEmpty(preview))
            {
                ast.Children.Add(new Border
                {
                    Background = UiTheme.InputBg,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 2, 0, 8),
                    Child = new TextBlock { Text = preview, FontFamily = UiTheme.MonoFont, FontSize = 11.5, Foreground = UiTheme.InkSecondary, TextWrapping = TextWrapping.Wrap },
                });
            }
            var abtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var denyB = UiTheme.CreatePillButton("拒绝");
            denyB.Margin = new Thickness(0, 0, 8, 0);
            denyB.Click += async (_, _) => await SubmitApprovalAsync(runId, appId, false, false);
            var allowAllB = UiTheme.CreatePillButton("⚡ 本次任务全部放行", lagoon: true);
            allowAllB.Margin = new Thickness(0, 0, 8, 0);
            allowAllB.ToolTip = "批准本次操作，且本轮后续步骤自动放行（随时可点右下角「⏹ 停止」中止）";
            allowAllB.Click += async (_, _) => await SubmitApprovalAsync(runId, appId, true, true);
            var allowB = UiTheme.CreatePillButton("批准一次", primary: true);
            allowB.Click += async (_, _) => await SubmitApprovalAsync(runId, appId, true, false);
            abtns.Children.Add(denyB);
            abtns.Children.Add(allowAllB);
            abtns.Children.Add(allowB);
            ast.Children.Add(abtns);
            appCard.Child = ast;
            container.Children.Add(appCard);
        }

        return container;
    }

    private sealed record GroupSpeakerBubble(
        string RoleId,
        string RoleName,
        string AvatarKey,
        string Body,
        bool IsError,
        bool NeedsVerify,
        bool IsLive = false,
        bool IsPlaceholder = false);

    private List<GroupSpeakerBubble> ExtractGroupSpeakerBubbles(
        JsonObject run,
        JsonArray events,
        string status,
        string result,
        string error)
    {
        var bubbles = new List<GroupSpeakerBubble>();
        var runRoles = new List<string>();
        if (run["roles"] is JsonArray ra)
        {
            foreach (var r in ra)
            {
                string? s = r?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(s)) runRoles.Add(s);
            }
        }

        var hasGroupReply = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var verifyRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ev in events.OfType<JsonObject>())
        {
            string ep = ev["phase"]?.GetValue<string>() ?? "";
            string er = ev["role"]?.GetValue<string>() ?? "";
            if (ep == "group" && !string.IsNullOrWhiteSpace(ev["text"]?.GetValue<string>()))
                hasGroupReply.Add(er);
            else if (ep == "verification_required" && !string.IsNullOrWhiteSpace(er))
                verifyRoles.Add(er);
        }

        var spokenRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ev in events.OfType<JsonObject>())
        {
            string ep = ev["phase"]?.GetValue<string>() ?? "";
            string er = ev["role"]?.GetValue<string>() ?? "";
            string et = (ev["text"]?.GetValue<string>() ?? "").Trim();
            if (string.IsNullOrEmpty(er) || er == "user" || string.IsNullOrEmpty(et)) continue;

            if (ep == "group")
            {
                var rObj = FindRole(er);
                string rName = rObj?["name"]?.GetValue<string>() ?? er;
                string avKey = rObj?["avatar"]?.GetValue<string>() ?? er;
                bubbles.Add(new GroupSpeakerBubble(er, rName, avKey, et, false, verifyRoles.Contains(er)));
                spokenRoles.Add(er);
            }
            else if (ep is "error" or "verification_required" && !hasGroupReply.Contains(er) && !spokenRoles.Contains(er))
            {
                var rObj = FindRole(er);
                string rName = rObj?["name"]?.GetValue<string>() ?? er;
                string avKey = rObj?["avatar"]?.GetValue<string>() ?? er;
                bubbles.Add(new GroupSpeakerBubble(er, rName, avKey, et, true, ep == "verification_required" || verifyRoles.Contains(er)));
                spokenRoles.Add(er);
            }
        }

        // Fallback: split legacy "## 成员名\n\n正文" combined result if group events were absent
        if (bubbles.Count == 0 && !string.IsNullOrWhiteSpace(result))
        {
            string normalized = result.Replace("\r\n", "\n").Trim();
            if (normalized.StartsWith("## "))
            {
                var parts = System.Text.RegularExpressions.Regex.Split(normalized, @"(?:^|\n\n)##\s+");
                int idx = 0;
                foreach (string chunk in parts)
                {
                    if (string.IsNullOrWhiteSpace(chunk)) continue;
                    int nl = chunk.IndexOf('\n');
                    string heading = (nl >= 0 ? chunk[..nl] : chunk).Trim();
                    string body = (nl >= 0 ? chunk[(nl + 1)..] : "").Trim();
                    if (string.IsNullOrEmpty(body)) continue;

                    JsonObject? matchedRole = _roles.OfType<JsonObject>().FirstOrDefault(r =>
                        string.Equals(r["name"]?.GetValue<string>(), heading, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(r["id"]?.GetValue<string>(), heading, StringComparison.OrdinalIgnoreCase));

                    string rid = matchedRole?["id"]?.GetValue<string>()
                        ?? (idx < runRoles.Count ? runRoles[idx] : "lead");
                    matchedRole ??= FindRole(rid);
                    string rName = matchedRole?["name"]?.GetValue<string>() ?? heading;
                    string avKey = matchedRole?["avatar"]?.GetValue<string>() ?? rid;
                    bubbles.Add(new GroupSpeakerBubble(rid, rName, avKey, body, false, verifyRoles.Contains(rid)));
                    spokenRoles.Add(rid);
                    idx++;
                }
            }
            else
            {
                string rid = runRoles.FirstOrDefault() ?? "lead";
                var rObj = FindRole(rid);
                bubbles.Add(new GroupSpeakerBubble(
                    rid,
                    rObj?["name"]?.GetValue<string>() ?? rid,
                    rObj?["avatar"]?.GetValue<string>() ?? rid,
                    normalized,
                    false,
                    verifyRoles.Contains(rid)));
                spokenRoles.Add(rid);
            }
        }

        // Live streaming bubbles per speaking member while running
        if (status == "running")
        {
            bool addedLive = false;
            if (run["live"] is JsonArray liveArr && liveArr.Count > 0)
            {
                var liveByRole = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var li in liveArr.OfType<JsonObject>())
                {
                    string lr = li["role"]?.GetValue<string>() ?? "";
                    string lt = li["text"]?.GetValue<string>() ?? "";
                    if (string.IsNullOrEmpty(lr) || spokenRoles.Contains(lr) || string.IsNullOrEmpty(lt)) continue;
                    if (!liveByRole.TryGetValue(lr, out var list))
                    {
                        list = new List<string>();
                        liveByRole[lr] = list;
                    }
                    list.Add(lt);
                }
                foreach (var kv in liveByRole)
                {
                    var rObj = FindRole(kv.Key);
                    bubbles.Add(new GroupSpeakerBubble(
                        kv.Key,
                        rObj?["name"]?.GetValue<string>() ?? kv.Key,
                        rObj?["avatar"]?.GetValue<string>() ?? kv.Key,
                        string.Join("", kv.Value),
                        false,
                        false,
                        IsLive: true,
                        IsPlaceholder: false));
                    spokenRoles.Add(kv.Key);
                    addedLive = true;
                }
            }

            if (!addedLive)
            {
                string? nextRole = events.OfType<JsonObject>()
                    .LastOrDefault(e => e["phase"]?.GetValue<string>() == "active")?["role"]?.GetValue<string>();
                if (string.IsNullOrEmpty(nextRole) || spokenRoles.Contains(nextRole))
                    nextRole = runRoles.FirstOrDefault(r => !spokenRoles.Contains(r));
                if (!string.IsNullOrEmpty(nextRole))
                {
                    var rObj = FindRole(nextRole);
                    bubbles.Add(new GroupSpeakerBubble(
                        nextRole,
                        rObj?["name"]?.GetValue<string>() ?? nextRole,
                        rObj?["avatar"]?.GetValue<string>() ?? nextRole,
                        "✦ 正在思考与输入…",
                        false,
                        false,
                        IsLive: true,
                        IsPlaceholder: true));
                }
            }
        }

        if (bubbles.Count == 0 && !string.IsNullOrEmpty(error))
        {
            string rid = runRoles.FirstOrDefault() ?? "lead";
            var rObj = FindRole(rid);
            bubbles.Add(new GroupSpeakerBubble(
                rid,
                rObj?["name"]?.GetValue<string>() ?? rid,
                rObj?["avatar"]?.GetValue<string>() ?? rid,
                error,
                true,
                verifyRoles.Count > 0));
        }

        return bubbles;
    }

    private Border? CreateRoleProvenanceBadge(JsonObject run, string roleId)
    {
        string execHost = run["execution_host"]?.GetValue<string>() ?? "";
        string originHost = run["origin_host"]?.GetValue<string>() ?? "";
        string execLabel = run["execution_label"]?.GetValue<string>() ?? "";
        string host = !string.IsNullOrEmpty(execHost) ? execHost : (originHost == "server" ? "server" : "desktop");
        string hostTitle = host == "server" ? "云端服务器" : "本机电脑";

        string modelName = "";
        if (!string.IsNullOrEmpty(roleId) && run["usage"]?["roles"] is JsonNode usageRoles)
        {
            if (usageRoles is JsonObject roleObj && roleObj[roleId] is JsonObject rm)
            {
                modelName = rm["model"]?.GetValue<string>() ?? "";
            }
            else if (usageRoles is JsonArray roleArr)
            {
                foreach (var item in roleArr.OfType<JsonObject>())
                {
                    if (item["role"]?.GetValue<string>() == roleId)
                    {
                        modelName = item["model"]?.GetValue<string>() ?? "";
                        if (!string.IsNullOrEmpty(modelName)) break;
                    }
                }
            }
        }

        if (string.IsNullOrEmpty(modelName) && !string.IsNullOrEmpty(roleId) && run["events"] is JsonArray evs)
        {
            for (int i = evs.Count - 1; i >= 0; i--)
            {
                if (evs[i] is not JsonObject ev) continue;
                if (ev["phase"]?.GetValue<string>() == "active" && ev["role"]?.GetValue<string>() == roleId)
                {
                    string raw = ev["text"]?.GetValue<string>() ?? "";
                    var segs = raw.Split(" · ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var picked = new List<string>();
                    for (int j = 1; j < segs.Length; j++)
                    {
                        string p = segs[j];
                        if (p is "本机电脑" or "云端服务器" or "low" or "medium" or "high" or "默认思考级别") continue;
                        picked.Add(p);
                    }
                    if (picked.Count > 0)
                    {
                        modelName = picked[^1];
                        break;
                    }
                }
            }
        }

        if (string.IsNullOrEmpty(modelName) && !string.IsNullOrEmpty(execLabel))
        {
            modelName = execLabel
                .Replace("本机电脑 · ", "")
                .Replace("云端服务器 · ", "")
                .Replace("本机电脑", "")
                .Replace("云端服务器", "")
                .Trim(' ', '·');
        }

        string label = string.IsNullOrEmpty(modelName) ? hostTitle : $"{hostTitle} · {modelName}";
        return CreateProvenanceBadge(host, label);
    }

    private FrameworkElement CreateStarryStepTrace(JsonArray events)
    {
        var wrap = new StackPanel();
        var logBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(148, 9, 14, 34)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(62, 108, 132, 224)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(11, 8, 11, 8),
            Margin = new Thickness(0, 6, 0, 2),
            Visibility = Visibility.Collapsed,
        };
        var logStack = new StackPanel();
        int count = 0;
        foreach (var ev in events.OfType<JsonObject>())
        {
            string er = ev["role"]?.GetValue<string>() ?? "";
            string ep = ev["phase"]?.GetValue<string>() ?? "";
            string et = ev["text"]?.GetValue<string>() ?? "";
            if (er == "user" && ep is not ("tool_approved" or "tool_denied")) continue;
            count++;

            (string tagLabel, Brush dotBrush, Brush tagBg, Brush tagFg) = ep switch
            {
                "active" => ("启动大脑", UiTheme.BrushHex("#818CF8"), UiTheme.BrushHex("#1D2152"), UiTheme.BrushHex("#C7D2FE")),
                "native_tool" or "tool_call" => ("调用工具", UiTheme.Lagoon, UiTheme.BrushHex("#102749"), UiTheme.BrushHex("#7DD3FC")),
                "subagent_batch" => ("并发派发", UiTheme.BrushHex("#C084FC"), UiTheme.BrushHex("#25194D"), UiTheme.BrushHex("#E9D5FF")),
                "subagent_done" => ("子代理完成", UiTheme.Lagoon, UiTheme.BrushHex("#102749"), UiTheme.BrushHex("#7DD3FC")),
                "subagent_error" => ("子代理失败", UiTheme.DangerText, UiTheme.DangerSoft, UiTheme.DangerText),
                "skill_active" => ("技能 SOP", UiTheme.BrushHex("#A78BFA"), UiTheme.BrushHex("#221C4D"), UiTheme.BrushHex("#DDD6FE")),
                "context_ref" => ("上下文引用", UiTheme.Lagoon, UiTheme.BrushHex("#102749"), UiTheme.BrushHex("#7DD3FC")),
                "file_diff" => ("文件改动", UiTheme.AmberText, UiTheme.AmberSoft, UiTheme.AmberText),
                "tool_request" => ("申请批准", UiTheme.AmberText, UiTheme.AmberSoft, UiTheme.AmberText),
                "tool_approved" => ("已批准", UiTheme.Lagoon, UiTheme.BrushHex("#102749"), UiTheme.BrushHex("#7DD3FC")),
                "tool_denied" => ("已拒绝", UiTheme.DangerText, UiTheme.DangerSoft, UiTheme.DangerText),
                "tool_running" => ("执行中", UiTheme.BrushHex("#818CF8"), UiTheme.BrushHex("#1D2152"), UiTheme.BrushHex("#C7D2FE")),
                "tool_result" => ("工具返回", UiTheme.BrushHex("#A78BFA"), UiTheme.BrushHex("#221C4D"), UiTheme.BrushHex("#DDD6FE")),
                "approval" => ("等待批准", UiTheme.AmberText, UiTheme.AmberSoft, UiTheme.AmberText),
                "error" or "tool_error" => ("执行中断", UiTheme.DangerText, UiTheme.DangerSoft, UiTheme.DangerText),
                "verification_required" => ("需要验证", UiTheme.AmberText, UiTheme.AmberSoft, UiTheme.AmberText),
                _ => ("过程记录", UiTheme.InkMuted, UiTheme.BrushHex("#161F3E"), UiTheme.InkSecondary),
            };

            string cleanText = et.Replace("conversation · ", "").Trim();
            if (ep == "file_diff" && cleanText.StartsWith("{"))
            {
                try
                {
                    var dobj = JsonNode.Parse(cleanText)?.AsObject();
                    string rel = dobj?["rel_path"]?.GetValue<string>() ?? "文件";
                    int addN = dobj?["added"]?.GetValue<int>() ?? 0;
                    int delN = dobj?["removed"]?.GetValue<int>() ?? 0;
                    string cpid = dobj?["checkpoint_id"]?.GetValue<string>() ?? "";
                    cleanText = $"{rel}（+{addN} / -{delN} 行 · 检查点 {cpid}，可在左侧「变更」中查看高亮 Diff 或一键回滚）";
                }
                catch { }
            }
            if (ep == "tool_request" && cleanText.StartsWith("{"))
            {
                try
                {
                    var obj = JsonNode.Parse(cleanText)?.AsObject();
                    string lbl = obj?["label"]?.GetValue<string>()?.Trim() ?? "本机工具操作";
                    string tgt = (obj?["target"]?.GetValue<string>() ?? obj?["detail"]?.GetValue<string>() ?? "")
                        .Replace("\r", " ").Replace("\n", " ").Trim();
                    cleanText = string.IsNullOrEmpty(tgt) ? lbl : $"{lbl} · {tgt}";
                }
                catch { }
            }
            if (cleanText.Length > 140) cleanText = cleanText[..140] + "…";

            var rowDock = new DockPanel { Margin = new Thickness(0, 2.5, 0, 2.5), LastChildFill = true };
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = dotBrush,
                Margin = new Thickness(0, 6, 7, 0),
                VerticalAlignment = VerticalAlignment.Top,
            };
            DockPanel.SetDock(dot, Dock.Left);
            rowDock.Children.Add(dot);

            var phaseChip = new Border
            {
                Background = tagBg,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(0, 1, 8, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = tagLabel, FontSize = 10.4, FontWeight = FontWeights.Medium, Foreground = tagFg },
            };
            DockPanel.SetDock(phaseChip, Dock.Left);
            rowDock.Children.Add(phaseChip);

            if (ep == "file_diff")
            {
                var openDiffBtn = UiTheme.CreatePillButton("↩ Diff / 撤销", lagoon: true);
                openDiffBtn.Padding = new Thickness(7, 1, 7, 1);
                openDiffBtn.FontSize = 10.2;
                openDiffBtn.Margin = new Thickness(8, 0, 0, 0);
                openDiffBtn.VerticalAlignment = VerticalAlignment.Top;
                openDiffBtn.Click += (_, _) => OpenSafetyCenter("diff");
                DockPanel.SetDock(openDiffBtn, Dock.Right);
                rowDock.Children.Add(openDiffBtn);
            }

            rowDock.Children.Add(new TextBlock
            {
                Text = cleanText,
                FontSize = 11.4,
                Foreground = ep is "error" or "tool_error" or "subagent_error" ? UiTheme.DangerText : UiTheme.InkSecondary,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Top,
                LineHeight = 17,
            });
            logStack.Children.Add(rowDock);
        }
        logBorder.Child = logStack;

        var togglePill = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(95, 16, 24, 54)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(46, 148, 168, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 3, 10, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.Hand,
        };
        var toggleLabel = new TextBlock
        {
            Text = $"▸ 执行过程 · {Math.Max(count, 1)} 步",
            FontSize = 11.2,
            Foreground = UiTheme.InkMuted,
        };
        togglePill.Child = toggleLabel;
        togglePill.MouseEnter += (_, _) =>
        {
            togglePill.Background = UiTheme.CardHover;
            toggleLabel.Foreground = UiTheme.InkSecondary;
        };
        togglePill.MouseLeave += (_, _) =>
        {
            togglePill.Background = new SolidColorBrush(Color.FromArgb(95, 16, 24, 54));
            toggleLabel.Foreground = UiTheme.InkMuted;
        };
        togglePill.MouseLeftButtonUp += (_, _) =>
        {
            bool open = logBorder.Visibility != Visibility.Visible;
            logBorder.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            toggleLabel.Text = open
                ? $"▾ 收起过程 · {Math.Max(count, 1)} 步"
                : $"▸ 执行过程 · {Math.Max(count, 1)} 步";
        };

        wrap.Children.Add(togglePill);
        wrap.Children.Add(logBorder);
        return wrap;
    }

    private static Border CreateProvenanceBadge(string host, string label)
    {
        if (label.Contains("等待电脑"))
            return UiTheme.CreateBadge("⏳ " + label, UiTheme.AmberSoft, UiTheme.AmberText, UiTheme.AmberBorder);
        if (host == "server" || label.Contains("云端服务器"))
            return UiTheme.CreateBadge("☁ " + label, UiTheme.LagoonSoft, UiTheme.Lagoon, UiTheme.BrushHex("#284D8A"));
        return UiTheme.CreateBadge("💻 " + label, UiTheme.SpruceSoft, UiTheme.BrushHex("#C4B5FD"), UiTheme.BrushHex("#433A8A"));
    }

    // =====================================================================
    // Right Drawer (Deliverable Full View, Roster & Task Inbox)
    // =====================================================================
    private void SetDrawer(string kind)
    {
        _drawerKind = kind;
        if (string.IsNullOrEmpty(kind))
        {
            _drawerCol.Width = new GridLength(0);
            _rightDrawer.Visibility = Visibility.Collapsed;
            SpatialGlass.SetDepthRecede(_stageHost, false);
            return;
        }
        _drawerCol.Width = new GridLength(364);
        _rightDrawer.Visibility = Visibility.Visible;
        SpatialGlass.SetDepthRecede(_stageHost, true);
        RenderDrawer();
        UiMotion.SlideFadeIn(_rightDrawer, fromY: 0, fromX: 26, durationMs: 220);
    }

    private void RenderDrawer()
    {
        _drawerContent.Children.Clear();
        if (_drawerKind == "inbox")
        {
            _drawerTitle.Text = "星轨任务看板";
            _drawerTabsRow.Visibility = Visibility.Collapsed;

            if (_recentRuns.Count == 0)
            {
                _drawerContent.Children.Add(new TextBlock { Text = "暂无任务记录。", Foreground = UiTheme.InkMuted, Margin = new Thickness(0, 12, 0, 0) });
                return;
            }

            foreach (var r in _recentRuns.OfType<JsonObject>())
            {
                string rid = r["id"]?.GetValue<string>() ?? "";
                string room = r["room"]?.GetValue<string>() ?? "role:lead";
                string sess = r["session"]?.GetValue<string>() ?? "main";
                string st = r["status"]?.GetValue<string>() ?? "";
                string pr = r["prompt"]?.GetValue<string>() ?? "";
                string execLbl = r["execution_label"]?.GetValue<string>() ?? "";

                var itemCard = new Border
                {
                    Background = UiTheme.CardWhite,
                    BorderBrush = UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 0, 0, 8),
                    Cursor = Cursors.Hand,
                };
                var sp = new StackPanel();
                var top = new DockPanel { LastChildFill = false };
                top.Children.Add(UiTheme.CreateBadge(st, UiTheme.SpruceSoft, UiTheme.Lagoon));
                if (!string.IsNullOrEmpty(execLbl))
                {
                    var eb = new TextBlock { Text = execLbl, FontSize = 10.5, Foreground = UiTheme.InkMuted, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(eb, Dock.Right);
                    top.Children.Add(eb);
                }
                sp.Children.Add(top);
                sp.Children.Add(new TextBlock { Text = pr, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.InkPrimary, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 2) });
                itemCard.Child = sp;
                itemCard.MouseLeftButtonUp += async (_, _) =>
                {
                    await OpenConversationAsync(room, sess);
                };
                _drawerContent.Children.Add(itemCard);
            }
            return;
        }

        // Details / Deliverable Mode
        _drawerTitle.Text = "会话详情与交付";
        _drawerTabsRow.Visibility = Visibility.Visible;
        _drawerMembersTab.Background = !_drawerShowResult ? UiTheme.NebulaGradient : UiTheme.CardWhite;
        _drawerMembersTab.Foreground = !_drawerShowResult ? Brushes.White : UiTheme.InkPrimary;
        _drawerResultTab.Background = _drawerShowResult ? UiTheme.NebulaGradient : UiTheme.CardWhite;
        _drawerResultTab.Foreground = _drawerShowResult ? Brushes.White : UiTheme.InkPrimary;

        if (!_drawerShowResult)
        {
            var editBtn = UiTheme.CreatePillButton("编辑角色与模型连接…", lagoon: true);
            editBtn.Margin = new Thickness(0, 0, 0, 10);
            editBtn.Click += (_, _) => OpenRoleEditor(false);
            _drawerContent.Children.Add(editBtn);

            foreach (var r in _roles.OfType<JsonObject>())
            {
                var rc = new Border
                {
                    Background = UiTheme.CardWhite,
                    BorderBrush = UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(11, 8, 11, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                };
                var dk = new DockPanel();
                string rAvKey = r["avatar"]?.GetValue<string>() ?? r["id"]?.GetValue<string>() ?? "";
                var avCtrl = new AvatarControl(rAvKey, 32) { Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(avCtrl, Dock.Left);
                dk.Children.Add(avCtrl);

                var dossierBtn = UiTheme.CreatePillButton("档案", quiet: true);
                dossierBtn.Padding = new Thickness(8, 2, 8, 2);
                dossierBtn.FontSize = 11;
                dossierBtn.Foreground = UiTheme.Lagoon;
                dossierBtn.VerticalAlignment = VerticalAlignment.Center;
                dossierBtn.Margin = new Thickness(6, 0, 0, 0);
                var capturedRole = r;
                dossierBtn.Click += (_, _) => OpenCharacterDossierDialog(capturedRole);
                DockPanel.SetDock(dossierBtn, Dock.Right);
                dk.Children.Add(dossierBtn);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock { Text = $"{r["name"]?.GetValue<string>()} · {r["model"]?.GetValue<string>() ?? r["provider"]?.GetValue<string>()}", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = r["description"]?.GetValue<string>() ?? "", FontSize = 11.3, Foreground = UiTheme.InkSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                dk.Children.Add(info);
                rc.Child = dk;
                _drawerContent.Children.Add(rc);
            }
        }
        else
        {
            var target = _detailRun ?? _currentRun;
            if (target == null)
            {
                _drawerContent.Children.Add(new TextBlock { Text = "当前会话暂无交付成稿。", Foreground = UiTheme.InkMuted });
                return;
            }
            string fullDoc = BuildDeliverableText(target);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var copyBtn = UiTheme.CreatePillButton("复制全文", primary: true);
            copyBtn.Margin = new Thickness(0, 0, 8, 0);
            copyBtn.Click += (_, _) =>
            {
                Clipboard.SetText(fullDoc);
                copyBtn.Content = "已复制 ✓";
            };
            var saveMdBtn = UiTheme.CreatePillButton("另存为 .md");
            saveMdBtn.Click += (_, _) =>
            {
                var dlg = new SaveFileDialog { Filter = "Markdown 文档 (*.md)|*.md", FileName = "星穹小伴-交付成稿.md" };
                if (dlg.ShowDialog(this) == true) File.WriteAllText(dlg.FileName, fullDoc, Encoding.UTF8);
            };
            actions.Children.Add(copyBtn);
            actions.Children.Add(saveMdBtn);
            _drawerContent.Children.Add(actions);

            _drawerContent.Children.Add(new Border
            {
                Background = UiTheme.CardWhite,
                BorderBrush = UiTheme.LineBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14),
                Child = UiTheme.CreateMarkdownElement(fullDoc, UiTheme.InkPrimary, 13.0),
            });
        }
    }

    private static string BuildDeliverableText(JsonObject run)
    {
        var events = run["events"]?.AsArray() ?? new JsonArray();
        var workBlocks = events.OfType<JsonObject>()
            .Where(e => e["phase"]?.GetValue<string>() is "work" or "revision")
            .Select(e => e["text"]?.GetValue<string>() ?? "")
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToList();
        string summary = run["result"]?.GetValue<string>() ?? "";
        if (workBlocks.Count == 0) return summary;
        string combined = string.Join("\n\n---\n\n", workBlocks);
        if (!string.IsNullOrWhiteSpace(summary) && !combined.Contains(summary))
            combined += "\n\n---\n【总管小结】\n" + summary;
        return combined;
    }

    // =====================================================================
    // Floating Meter HUD (Token Usage + Model & Thinking Switcher)
    // =====================================================================
    public async Task OpenMeterHudAsync()
    {
        RenderMeterUsagePane();
        if (_meterShowModel) await PopulateMeterModelPaneAsync();
        _meterPopup.IsOpen = true;
    }

    public async Task OpenMeterModelHudForTest()
    {
        _meterShowModel = true;
        _meterUsagePane.Visibility = Visibility.Collapsed;
        _meterModelPane.Visibility = Visibility.Visible;
        await PopulateMeterModelPaneAsync();
        _meterPopup.IsOpen = true;
    }

    public void SetModeForTest(string mode)
    {
        ActiveMode = mode;
        UpdateScopeUi();
    }

    public async Task<Window> CreateMeterModelPreviewForTestAsync()
    {
        _meterShowModel = true;
        _meterUsagePane.Visibility = Visibility.Collapsed;
        _meterModelPane.Visibility = Visibility.Visible;
        await PopulateMeterModelPaneAsync();
        var host = new Border
        {
            Background = UiTheme.MakeLinear("#141C3C", "#19234B", 90),
            BorderBrush = UiTheme.BrushHex("#4E5BA6"),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16, 12, 16, 14),
            Width = 392,
            Child = BuildSubagentPoolCard(),
        };
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FontFamily = UiTheme.BodyFont,
            Content = host,
        };
        return w;
    }

    private void RenderMeterUsagePane()
    {
        _meterUsagePane.Children.Clear();
        var usage = _currentRun?["usage"]?.AsObject();
        var totals = usage?["totals"]?.AsObject();
        int calls = usage?["calls"]?.GetValue<int>() ?? 0;

        string Fmt(string key) => totals?[key] != null ? $"{totals[key]!.GetValue<long>():N0}" : "—";
        string hitRate = usage?["cache_hit_rate"] != null
            ? $"{usage["cache_hit_rate"]!.GetValue<double>() * 100:F1}%"
            : "—";

        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 2, 0, 8) };
        void AddStat(string k, string v)
        {
            var b = new Border
            {
                Background = UiTheme.CardSoft,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(3),
            };
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = k, FontSize = 10.5, Foreground = UiTheme.InkMuted });
            s.Children.Add(new TextBlock { Text = v, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, Margin = new Thickness(0, 2, 0, 0) });
            b.Child = s;
            grid.Children.Add(b);
        }
        AddStat("输入 Token", Fmt("input_tokens"));
        AddStat("输出 Token", Fmt("output_tokens"));
        AddStat("缓存命中率", hitRate);
        AddStat("缓存读取", Fmt("cache_read_tokens"));
        AddStat("缓存写入", Fmt("cache_write_tokens"));
        AddStat("模型调用数", calls > 0 ? $"{calls} 次" : "—");
        _meterUsagePane.Children.Add(grid);
        _meterUsagePane.Children.Add(new TextBlock
        {
            Text = calls > 0 ? "展示当前会话最后一轮真实接口上报的 Token 统计。" : "发送消息后自动汇总本轮 Token 与缓存命中率。",
            FontSize = 11,
            Foreground = UiTheme.InkSecondary,
        });
    }

    private async Task PopulateMeterModelPaneAsync()
    {
        _meterModelPane.Children.Clear();
        string roleId = CurrentView.StartsWith("role:") ? CurrentView[5..] : "lead";
        try
        {
            var info = await Engine.GetAsync($"/api/models?role={Uri.EscapeDataString(roleId)}");
            string curProvider = info["provider"]?.GetValue<string>() ?? "";
            string curModel = info["model"]?.GetValue<string>() ?? "";
            JsonNode? curThinkNode = info["thinking"];
            string curThink = curThinkNode?.ToString() ?? "";
            var models = info["choices"]?.AsArray() ?? info["models"]?.AsArray() ?? new JsonArray();

            _meterModelPane.Children.Add(new TextBlock
            {
                Text = $"当前成员：{FindRole(roleId)?["name"]?.GetValue<string>() ?? roleId} · 快速切换模型与思考强度（下次发送生效）",
                FontSize = 11.5,
                Foreground = UiTheme.InkSecondary,
                Margin = new Thickness(0, 0, 0, 6),
                TextWrapping = TextWrapping.Wrap,
            });

            var modelCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(8, 5, 8, 5) };
            var levelCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(8, 5, 8, 5) };

            foreach (var m in models.OfType<JsonObject>())
            {
                string mid = m["id"]?.GetValue<string>() ?? "";
                string mlbl = m["label"]?.GetValue<string>() ?? mid;
                var item = new ComboBoxItem { Content = mlbl, Tag = m };
                modelCombo.Items.Add(item);
                if (mid == curModel) modelCombo.SelectedItem = item;
            }
            if (modelCombo.SelectedItem == null && modelCombo.Items.Count > 0) modelCombo.SelectedIndex = 0;

            void SyncLevels()
            {
                levelCombo.Items.Clear();
                if (modelCombo.SelectedItem is ComboBoxItem { Tag: JsonObject mObj } && mObj["levels"] is JsonArray lvls && lvls.Count > 0)
                {
                    foreach (var lv in lvls)
                    {
                        string lStr = lv?.ToString() ?? "";
                        var li = new ComboBoxItem { Content = $"思考强度：{lStr}", Tag = lv?.DeepClone() };
                        levelCombo.Items.Add(li);
                        if (string.Equals(lStr, curThink, StringComparison.OrdinalIgnoreCase)) levelCombo.SelectedItem = li;
                    }
                    if (levelCombo.SelectedItem == null) levelCombo.SelectedIndex = 0;
                    levelCombo.Visibility = Visibility.Visible;
                }
                else levelCombo.Visibility = Visibility.Collapsed;
            }
            SyncLevels();
            modelCombo.SelectionChanged += (_, _) => SyncLevels();

            var btnRow = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 2, 0, 0) };
            var configApiBtn = UiTheme.CreatePillButton("🔑 配置官方 API…", lagoon: true);
            configApiBtn.Click += (_, _) =>
            {
                _meterPopup.IsOpen = false;
                OpenRoleEditor(createNew: false, preferApiMode: true);
            };
            DockPanel.SetDock(configApiBtn, Dock.Left);

            var applyBtn = UiTheme.CreatePillButton("应用设置", primary: true);
            applyBtn.Click += async (_, _) =>
            {
                if (modelCombo.SelectedItem is not ComboBoxItem { Tag: JsonObject chosen }) return;
                string mid = chosen["id"]?.GetValue<string>() ?? curModel;
                JsonNode? lvlNode = levelCombo.Visibility == Visibility.Visible
                    ? (levelCombo.SelectedItem as ComboBoxItem)?.Tag is JsonNode tn ? tn.DeepClone() : null
                    : null;
                try
                {
                    await Engine.PostAsync("/api/tuning", new JsonObject
                    {
                        ["id"] = roleId,
                        ["provider"] = curProvider,
                        ["previous_model"] = string.IsNullOrEmpty(curModel) ? null : curModel,
                        ["previous_thinking"] = curThinkNode?.DeepClone(),
                        ["model"] = mid,
                        ["thinking"] = lvlNode,
                    });
                    var settings = await Engine.GetAsync("/api/settings");
                    if (settings["roles"] is JsonArray updated) _roles = updated;
                    UpdateHeaderAndMentions();
                    UpdateScopeUi();
                    _meterPopup.IsOpen = false;
                }
                catch (Exception ex)
                {
                    ShowNotice(ex.Message);
                }
            };
            DockPanel.SetDock(applyBtn, Dock.Right);
            btnRow.Children.Add(configApiBtn);
            btnRow.Children.Add(applyBtn);

            _meterModelPane.Children.Add(modelCombo);
            _meterModelPane.Children.Add(levelCombo);
            _meterModelPane.Children.Add(btnRow);
        }
        catch (Exception ex)
        {
            _meterModelPane.Children.Add(new TextBlock { Text = ex.Message, Foreground = UiTheme.DangerText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            var fallbackBtn = UiTheme.CreatePillButton("🔑 配置官方 API（DeepSeek / 通义 / Kimi / OpenAI…）", primary: true);
            fallbackBtn.Click += (_, _) =>
            {
                _meterPopup.IsOpen = false;
                OpenRoleEditor(createNew: false, preferApiMode: true);
            };
            _meterModelPane.Children.Add(fallbackBtn);
        }

        // 固定 dsv4.1 高并发子代理池设置卡（跨全部强模型共享生效）
        try
        {
            var latestSettings = await Engine.GetAsync("/api/settings");
            if (latestSettings["subagent"] is JsonObject sa) _subagentConfig = sa;
        }
        catch { }
        _meterModelPane.Children.Add(BuildSubagentPoolCard());
    }

    private Border BuildSubagentPoolCard()
    {
        bool enabled = _subagentConfig["enabled"]?.GetValue<bool>() ?? true;
        bool ready = _subagentConfig["ready"]?.GetValue<bool>() ?? false;
        string model = _subagentConfig["model"]?.GetValue<string>() ?? "deepseek-v4.1-flash";
        int maxConc = _subagentConfig["max_concurrency"]?.GetValue<int>() ?? 6;

        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(148, 17, 22, 54)),
            BorderBrush = UiTheme.BrushHex("#4E4296"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(11, 9, 11, 10),
            Margin = new Thickness(0, 12, 0, 0),
        };
        var sp = new StackPanel();

        var topDock = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 6) };
        var statusBadge = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var statusTb = new TextBlock { FontSize = 10.4, FontWeight = FontWeights.SemiBold };
        statusBadge.Child = statusTb;

        void RefreshBadge(bool curEnabled, bool curReady, int curConc)
        {
            if (!curReady)
            {
                statusBadge.Background = UiTheme.AmberSoft;
                statusTb.Foreground = UiTheme.AmberText;
                statusTb.Text = "需配置 OpenCode Key";
            }
            else if (curEnabled)
            {
                statusBadge.Background = UiTheme.LagoonSoft;
                statusTb.Foreground = UiTheme.Lagoon;
                statusTb.Text = $"✓ {model} · {curConc} 路就绪";
            }
            else
            {
                statusBadge.Background = UiTheme.CardSoft;
                statusTb.Foreground = UiTheme.InkMuted;
                statusTb.Text = "已暂停";
            }
        }
        RefreshBadge(enabled, ready, maxConc);

        DockPanel.SetDock(statusBadge, Dock.Right);
        topDock.Children.Add(statusBadge);
        topDock.Children.Add(new TextBlock
        {
            Text = "⚡ 高并发子代理池",
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = UiTheme.BrushHex("#E9D5FF"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        sp.Children.Add(topDock);

        var enableCheck = new CheckBox
        {
            Content = $"强模型固定使用 {model} 并发子代理",
            IsChecked = enabled,
            Foreground = UiTheme.InkPrimary,
            FontSize = 11.6,
            Margin = new Thickness(0, 0, 0, 6),
        };
        sp.Children.Add(enableCheck);

        var concRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        concRow.Children.Add(new TextBlock
        {
            Text = "并发上限：",
            FontSize = 11.2,
            Foreground = UiTheme.InkSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 2),
        });

        var concButtons = new Dictionary<int, Button>();
        void StyleConcButtons(int activeN)
        {
            foreach (var (n, b) in concButtons)
            {
                bool active = n == activeN;
                b.Background = active ? UiTheme.NebulaGradient : UiTheme.CardSoft;
                b.Foreground = active ? Brushes.White : UiTheme.InkSecondary;
                b.BorderBrush = active ? UiTheme.BrushHex("#8F7EFF") : UiTheme.LineBorder;
            }
        }

        async Task SaveSubagentPatchAsync(JsonObject patch)
        {
            try
            {
                var updated = await Engine.PostAsync("/api/subagents/config", patch);
                _subagentConfig = updated;
                bool uEn = updated["enabled"]?.GetValue<bool>() ?? enabled;
                bool uRd = updated["ready"]?.GetValue<bool>() ?? ready;
                int uCc = updated["max_concurrency"]?.GetValue<int>() ?? maxConc;
                enableCheck.IsChecked = uEn;
                RefreshBadge(uEn, uRd, uCc);
                StyleConcButtons(uCc);
                UpdateScopeUi();
            }
            catch (Exception ex)
            {
                ShowNotice("更新子代理池失败：" + ex.Message);
            }
        }

        enableCheck.Click += async (_, _) =>
        {
            await SaveSubagentPatchAsync(new JsonObject { ["enabled"] = enableCheck.IsChecked == true });
        };

        foreach (int n in new[] { 2, 4, 6, 8, 10 })
        {
            int capturedN = n;
            var pill = UiTheme.CreatePillButton($"{n} 路");
            pill.Padding = new Thickness(8, 2, 8, 2);
            pill.FontSize = 11;
            pill.Margin = new Thickness(0, 0, 5, 2);
            pill.Click += async (_, _) => await SaveSubagentPatchAsync(new JsonObject { ["max_concurrency"] = capturedN });
            concButtons[n] = pill;
            concRow.Children.Add(pill);
        }
        StyleConcButtons(maxConc);
        sp.Children.Add(concRow);

        sp.Children.Add(new TextBlock
        {
            Text = "ACP（总管等）通过原生 MCP 自动调度；API 角色通过原生工具自动调度；「聊天方式」选高并发模式可显式拆单。",
            FontSize = 10.6,
            Foreground = UiTheme.InkMuted,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 15,
        });

        card.Child = sp;
        return card;
    }

    // =====================================================================
    // Sending Messages, Sessions, Approvals & Native Dialogs
    // =====================================================================
    public async Task SendCurrentAsync()
    {
        ShowNotice("");
        string text = _promptInput.Text.Trim();
        try
        {
            if (CurrentView == "machine")
            {
                string op = (_machineToolCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "list";
                var toolObj = new JsonObject { ["op"] = op };
                if (op != "powershell") toolObj["path"] = _machinePathInput.Text.Trim();
                if (op == "write")
                {
                    toolObj["text"] = _promptInput.Text;
                    toolObj["overwrite"] = _machineOverwriteCheck.IsChecked == true;
                }
                if (op == "powershell") toolObj["script"] = _promptInput.Text;

                var payload = new JsonObject
                {
                    ["request_id"] = "req_" + Guid.NewGuid().ToString("N"),
                    ["mode"] = "machine",
                    ["runtime"] = "manual",
                    ["local"] = true,
                    ["prompt"] = string.IsNullOrEmpty(text) ? op : text,
                    ["tool"] = toolObj,
                };
                _sendBtn.IsEnabled = false;
                _starfield.TriggerWarp(1.1);
                var res = await Engine.PostAsync("/api/runs", payload);
                string runId = res["id"]?.GetValue<string>() ?? "";
                _promptInput.Clear();
                _drafts.Remove(CurrentConvKey());
                await AttachNewlyStartedRunAsync(runId);
                return;
            }

            if (string.IsNullOrEmpty(text) && _pendingAttachments.Count == 0) return;
            string sendText = text;
            if (CurrentView.StartsWith("group:") && _selectedMentions.Count > 0 && !string.IsNullOrEmpty(sendText))
            {
                string prefix = string.Join(" ", _selectedMentions.Select(m => "@" + m));
                if (!sendText.Contains("@")) sendText = prefix + " " + sendText;
            }

            string mode = CurrentView.StartsWith("group:") ? "group"
                : CurrentView == "role:lead" ? ActiveMode
                : (ActiveMode == "fanout" ? "fanout" : "chat");
            string roleId = CurrentView.StartsWith("role:")
                ? (mode == "dispatch" ? _dispatchTargetRole : CurrentView[5..])
                : "lead";
            var attSnapshot = _pendingAttachments.ToList();
            string displayTxt = !string.IsNullOrWhiteSpace(sendText)
                ? sendText
                : (attSnapshot.Count == 1 ? $"[附件] {attSnapshot[0].Name}" : $"[{attSnapshot.Count} 个附件]");

            var item = new QueuedMessage(
                Id: "q_" + Guid.NewGuid().ToString("N")[..8],
                Room: CurrentView,
                Session: CurrentSession,
                Epoch: CurrentEpoch,
                Mode: mode,
                RoleId: roleId,
                Prompt: sendText,
                DisplayText: displayTxt,
                Local: _localModelCheck.IsChecked == true,
                AllowCloudTools: _cloudToolsCheck.IsChecked == true || _computerUseEnabled,
                AllowWorkspaceEdits: _allowEditsCheck.IsChecked == true || _computerUseEnabled,
                WebSearch: _webSearchEnabled && _localModelCheck.IsChecked != true,
                ComputerUse: _computerUseEnabled,
                LeadRouting: CurrentView == "role:lead" && mode == "chat",
                Attachments: attSnapshot);

            string convKey = item.Room + "::" + item.Session;
            bool shouldQueue = IsCurrentRoomBusy() || CurrentQueueCount() > 0 || _flushingConvKeys.Contains(convKey);
            if (shouldQueue)
            {
                EnqueueMessage(item, announce: true);
                _promptInput.Clear();
                _pendingAttachments.Clear();
                RenderPendingAttachments();
                _drafts.Remove(convKey);
                UpdateSendEnabled();
                _promptInput.Focus();
                return;
            }

            _sendBtn.IsEnabled = false;
            _starfield.TriggerWarp(1.1);
            try
            {
                string runId = await DispatchQueuedItemAsync(item, useCurrentRoomState: true);
                _promptInput.Clear();
                _pendingAttachments.Clear();
                RenderPendingAttachments();
                _drafts.Remove(convKey);
                await AttachNewlyStartedRunAsync(runId);
            }
            catch (Exception ex) when (ex.Message.Contains("上一回合包含本机工具结果"))
            {
                if (PromptEnableCloudToolsContinuation())
                {
                    var allowedItem = item with { AllowCloudTools = true };
                    string runId = await DispatchQueuedItemAsync(allowedItem, useCurrentRoomState: true);
                    _promptInput.Clear();
                    _pendingAttachments.Clear();
                    RenderPendingAttachments();
                    _drafts.Remove(convKey);
                    await AttachNewlyStartedRunAsync(runId);
                }
                else
                {
                    UpdateSendEnabled();
                }
            }
            catch (Exception ex) when (ex.Message.Contains("对方还在回复"))
            {
                // 极窄竞态下后端刚进入回复态时自动无感转入待发队列，不报打断错误
                EnqueueMessage(item, announce: true);
                _promptInput.Clear();
                _pendingAttachments.Clear();
                RenderPendingAttachments();
                _drafts.Remove(convKey);
                UpdateSendEnabled();
            }
        }
        catch (Exception ex)
        {
            ShowNotice(ex.Message);
            UpdateSendEnabled();
        }
    }

    private void EnqueueMessage(QueuedMessage item, bool announce)
    {
        string convKey = item.Room + "::" + item.Session;
        if (!_queuedByConv.TryGetValue(convKey, out var list))
        {
            list = new List<QueuedMessage>();
            _queuedByConv[convKey] = list;
        }
        list.Add(item);
        if (convKey == CurrentConvKey())
        {
            RenderQueueBar();
            UpdateSendEnabled();
        }
        if (announce)
        {
            ShowNotice($"⏳ 已加入待发队列（第 {list.Count} 条），当前回复结束后自动发送。", "info");
        }
    }

    private void ClearCurrentQueue()
    {
        string convKey = CurrentConvKey();
        if (_queuedByConv.Remove(convKey))
        {
            RenderQueueBar();
            UpdateSendEnabled();
            ShowNotice("已清空当前会话的待发队列。", "info");
        }
    }

    private void RenderQueueBar()
    {
        string convKey = CurrentConvKey();
        if (CurrentView == "machine" || !_queuedByConv.TryGetValue(convKey, out var list) || list.Count == 0)
        {
            _queueBar.Visibility = Visibility.Collapsed;
            _queueItemsStack.Children.Clear();
            return;
        }

        bool busy = IsCurrentRoomBusy();
        _queueTitleText.Text = busy
            ? $"⏳ 待发队列（{list.Count} 条）· 当前回复完成后自动按顺序发送"
            : $"⏳ 待发队列（{list.Count} 条）· 正在准备发送下一条…";
        _queueItemsStack.Children.Clear();

        for (int i = 0; i < list.Count; i++)
        {
            var qItem = list[i];
            int idx = i;
            var row = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(115, 22, 32, 68)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(62, 118, 144, 232)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 4.5, 6, 4.5),
                Margin = new Thickness(0, 0, 0, i < list.Count - 1 ? 4 : 0),
                ToolTip = qItem.DisplayText,
            };
            var dock = new DockPanel { LastChildFill = true };

            var numPill = new Border
            {
                Background = UiTheme.SpruceSoft,
                BorderBrush = UiTheme.BrushHex("#2C467A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(5.5, 1, 5.5, 1),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = $"#{idx + 1}",
                    FontFamily = UiTheme.MonoFont,
                    FontSize = 10.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiTheme.Lagoon,
                },
            };
            DockPanel.SetDock(numPill, Dock.Left);
            dock.Children.Add(numPill);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!busy && idx == 0)
            {
                var nowBtn = UiTheme.CreatePillButton("立即发", lagoon: true);
                nowBtn.Padding = new Thickness(7, 1.5, 7, 1.5);
                nowBtn.FontSize = 10.6;
                nowBtn.Margin = new Thickness(4, 0, 3, 0);
                nowBtn.Click += async (_, _) => await TryFlushQueuedMessagesAsync();
                actions.Children.Add(nowBtn);
            }

            var recallBtn = UiTheme.CreatePillButton("改字", quiet: true);
            recallBtn.Padding = new Thickness(7, 1.5, 7, 1.5);
            recallBtn.FontSize = 10.6;
            recallBtn.Foreground = UiTheme.InkSecondary;
            recallBtn.Margin = new Thickness(3, 0, 2, 0);
            recallBtn.ToolTip = "撤回到输入框修改后再发";
            recallBtn.Click += (_, _) =>
            {
                if (_queuedByConv.TryGetValue(convKey, out var cur))
                {
                    cur.RemoveAll(x => x.Id == qItem.Id);
                    if (cur.Count == 0) _queuedByConv.Remove(convKey);
                }
                if (!string.IsNullOrEmpty(qItem.Prompt))
                {
                    _promptInput.Text = string.IsNullOrWhiteSpace(_promptInput.Text)
                        ? qItem.Prompt
                        : _promptInput.Text.TrimEnd() + "\n" + qItem.Prompt;
                    _promptInput.Focus();
                    _promptInput.CaretIndex = _promptInput.Text.Length;
                }
                if (qItem.Attachments.Count > 0)
                {
                    foreach (var pa in qItem.Attachments)
                    {
                        if (_pendingAttachments.All(x => x.Id != pa.Id)) _pendingAttachments.Add(pa);
                    }
                    RenderPendingAttachments();
                }
                RenderQueueBar();
                UpdateSendEnabled();
            };
            actions.Children.Add(recallBtn);

            var delBtn = UiTheme.CreatePillButton("×", quiet: true);
            delBtn.Padding = new Thickness(6, 1, 6, 1);
            delBtn.FontSize = 11.5;
            delBtn.Foreground = UiTheme.InkMuted;
            delBtn.ToolTip = "移除这条待发消息";
            delBtn.Click += (_, _) =>
            {
                if (_queuedByConv.TryGetValue(convKey, out var cur))
                {
                    cur.RemoveAll(x => x.Id == qItem.Id);
                    if (cur.Count == 0) _queuedByConv.Remove(convKey);
                }
                RenderQueueBar();
                UpdateSendEnabled();
            };
            actions.Children.Add(delBtn);

            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);

            string previewText = qItem.DisplayText.Replace("\r", " ").Replace("\n", " ");
            if (qItem.Attachments.Count > 0 && !string.IsNullOrWhiteSpace(qItem.Prompt))
            {
                previewText += $"  [📎 {qItem.Attachments.Count}]";
            }
            dock.Children.Add(new TextBlock
            {
                Text = previewText,
                FontSize = 12,
                Foreground = UiTheme.InkPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            row.Child = dock;
            _queueItemsStack.Children.Add(row);
        }

        _queueBar.Visibility = Visibility.Visible;
    }

    private async Task<string> DispatchQueuedItemAsync(QueuedMessage item, bool useCurrentRoomState)
    {
        int epoch = item.Epoch;
        string? prevId = null;
        if (useCurrentRoomState && item.Room == CurrentView && item.Session == CurrentSession)
        {
            epoch = CurrentEpoch;
            prevId = _conversationRuns.LastOrDefault(r =>
                (r["epoch"]?.GetValue<int>() ?? 0) == CurrentEpoch
                && (r["status"]?.GetValue<string>() is "done" or "partial"))?["id"]?.GetValue<string>();
        }
        else
        {
            var roomData = await Engine.GetAsync($"/api/runs?room={Uri.EscapeDataString(item.Room)}&session={Uri.EscapeDataString(item.Session)}");
            epoch = roomData["epoch"]?.GetValue<int>() ?? item.Epoch;
            var recentRuns = roomData["runs"]?.AsArray() ?? new JsonArray();
            prevId = recentRuns.OfType<JsonObject>()
                .FirstOrDefault(r => (r["epoch"]?.GetValue<int>() ?? 0) == epoch
                    && (r["status"]?.GetValue<string>() is "done" or "partial"))?["id"]?.GetValue<string>();
        }

        var payload = new JsonObject
        {
            ["request_id"] = "req_" + Guid.NewGuid().ToString("N"),
            ["mode"] = item.Mode,
            ["room"] = item.Room,
            ["role"] = item.RoleId,
            ["session"] = item.Session,
            ["epoch"] = epoch,
            ["runtime"] = "configured",
            ["local"] = item.Local,
            ["allow_cloud_tools"] = item.AllowCloudTools,
            ["allow_workspace_edits"] = item.AllowWorkspaceEdits,
            ["web_search"] = item.WebSearch,
            ["computer_use"] = item.ComputerUse,
            ["lead_routing"] = item.LeadRouting,
            ["prompt"] = item.Prompt,
        };
        if (item.Attachments.Count > 0)
        {
            var attIds = new JsonArray();
            foreach (var pa in item.Attachments) attIds.Add(pa.Id);
            payload["attachments"] = attIds;
        }
        if (!string.IsNullOrEmpty(prevId) && item.Mode is "chat" or "group" or "fanout")
        {
            payload["previous"] = prevId;
        }

        var res = await Engine.PostAsync("/api/runs", payload);
        return res["id"]?.GetValue<string>() ?? "";
    }

    private async Task AttachNewlyStartedRunAsync(string runId)
    {
        if (!string.IsNullOrEmpty(runId))
        {
            if (_streamFinalizing && _streamRunId != null) FinalizeActiveStreamCardInPlace();
            var created = await Engine.GetAsync($"/api/run?id={Uri.EscapeDataString(runId)}");
            _justSentRunId = runId;
            _conversationRuns.Add(created);
            _currentRun = created;
            _pollTimer.Interval = TimeSpan.FromMilliseconds(100);
            RenderMessages();
            RenderQueueBar();
            UpdateSendEnabled();
        }
        if (_currentRun?["status"]?.GetValue<string>() is not ("running" or "waiting_pc"))
        {
            await RefreshSidebarAsync();
        }
    }

    private async Task TryFlushQueuedMessagesAsync()
    {
        if (_queuedByConv.Count == 0) return;
        foreach (string convKey in _queuedByConv.Keys.ToList())
        {
            if (_flushingConvKeys.Contains(convKey)) continue;
            if (!_queuedByConv.TryGetValue(convKey, out var list) || list.Count == 0)
            {
                _queuedByConv.Remove(convKey);
                continue;
            }
            var next = list[0];
            bool isCurrent = convKey == CurrentConvKey();
            if (isCurrent)
            {
                if (IsCurrentRoomBusy()) continue;
                // 若上一条回复正处于最后几百毫秒的丝滑收尾吐字期，等它吐完再无缝接发下一条
                if (_streamFinalizing && _streamRunId != null) continue;
            }
            else
            {
                bool bgBusy = _activeRuns.OfType<JsonObject>().Any(r =>
                    r["room"]?.GetValue<string>() == next.Room
                    && (r["session"]?.GetValue<string>() ?? "main") == next.Session
                    && r["status"]?.GetValue<string>() is "running" or "waiting_pc");
                if (bgBusy) continue;
            }

            _flushingConvKeys.Add(convKey);
            try
            {
                string runId = await DispatchQueuedItemAsync(next, useCurrentRoomState: isCurrent);
                list.Remove(next);
                if (list.Count == 0) _queuedByConv.Remove(convKey);
                if (convKey == CurrentConvKey())
                {
                    _starfield.TriggerWarp(0.85);
                    await AttachNewlyStartedRunAsync(runId);
                }
                else
                {
                    await RefreshSidebarAsync();
                }
            }
            catch (Exception ex) when (ex.Message.Contains("上一回合包含本机工具结果"))
            {
                if (convKey == CurrentConvKey() && PromptEnableCloudToolsContinuation())
                {
                    var allowedNext = next with { AllowCloudTools = true };
                    string runId = await DispatchQueuedItemAsync(allowedNext, useCurrentRoomState: true);
                    list.Remove(next);
                    if (list.Count == 0) _queuedByConv.Remove(convKey);
                    _starfield.TriggerWarp(0.85);
                    await AttachNewlyStartedRunAsync(runId);
                }
                else
                {
                    list.Remove(next);
                    if (list.Count == 0) _queuedByConv.Remove(convKey);
                    if (convKey == CurrentConvKey())
                    {
                        RenderQueueBar();
                        UpdateSendEnabled();
                    }
                    ShowNotice(ex.Message, "warning");
                }
            }
            catch (Exception ex) when (ex.Message.Contains("对方还在回复"))
            {
                // 后端尚未彻底释放上一轮状态，留待下个 100ms 轮询自动重试
            }
            catch (Exception ex)
            {
                list.Remove(next);
                if (list.Count == 0) _queuedByConv.Remove(convKey);
                if (convKey == CurrentConvKey())
                {
                    RenderQueueBar();
                    UpdateSendEnabled();
                }
                ShowNotice($"排队消息发送失败：{ex.Message}", "error");
            }
            finally
            {
                _flushingConvKeys.Remove(convKey);
            }
        }
    }

    public void EnqueuePreviewItemsForTest(string[] messages)
    {
        string convKey = CurrentConvKey();
        foreach (string msg in messages)
        {
            EnqueueMessage(new QueuedMessage(
                Id: "q_test_" + Guid.NewGuid().ToString("N")[..6],
                Room: CurrentView,
                Session: CurrentSession,
                Epoch: CurrentEpoch,
                Mode: "chat",
                RoleId: CurrentView.StartsWith("role:") ? CurrentView[5..] : "lead",
                Prompt: msg,
                DisplayText: msg,
                Local: false,
                AllowCloudTools: false,
                AllowWorkspaceEdits: false,
                WebSearch: false,
                ComputerUse: _computerUseEnabled,
                LeadRouting: false,
                Attachments: new List<PendingAttachment>()), announce: false);
        }
        RenderQueueBar();
        UpdateSendEnabled();
    }

    private Border CreateMicroActionChip(string iconKey, string label, string tooltip, Action onClick)
    {
        var tb = new TextBlock
        {
            Text = label,
            FontSize = 11.2,
            Foreground = UiTheme.InkMuted,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var icoHost = new Border
        {
            Margin = new Thickness(0, 0, 4.5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = UiTheme.CreateVectorIcon(iconKey, UiTheme.InkMuted, 11.5),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icoHost);
        row.Children.Add(tb);

        var chip = new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 3, 7, 3),
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Child = row,
        };
        chip.MouseEnter += (_, _) =>
        {
            chip.Background = new SolidColorBrush(Color.FromArgb(148, 25, 36, 78));
            chip.BorderBrush = new SolidColorBrush(Color.FromArgb(62, 130, 152, 240));
            tb.Foreground = UiTheme.InkPrimary;
            icoHost.Child = UiTheme.CreateVectorIcon(iconKey, UiTheme.InkPrimary, 11.5);
        };
        chip.MouseLeave += (_, _) =>
        {
            chip.Background = Brushes.Transparent;
            chip.BorderBrush = Brushes.Transparent;
            tb.Foreground = UiTheme.InkMuted;
            icoHost.Child = UiTheme.CreateVectorIcon(iconKey, UiTheme.InkMuted, 11.5);
        };
        chip.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        return chip;
    }

    private Border CreateCopyActionChip(string label, string textToCopy)
    {
        bool copied = false;
        var tb = new TextBlock
        {
            Text = label,
            FontSize = 11.2,
            Foreground = UiTheme.InkMuted,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var icoHost = new Border
        {
            Margin = new Thickness(0, 0, 4.5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = UiTheme.CreateVectorIcon("copy", UiTheme.InkMuted, 11.5),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icoHost);
        row.Children.Add(tb);

        var chip = new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 3, 7, 3),
            Cursor = Cursors.Hand,
            ToolTip = "一键复制到剪贴板",
            Child = row,
        };
        chip.MouseEnter += (_, _) =>
        {
            chip.Background = new SolidColorBrush(Color.FromArgb(148, 25, 36, 78));
            chip.BorderBrush = new SolidColorBrush(Color.FromArgb(62, 130, 152, 240));
            if (!copied)
            {
                tb.Foreground = UiTheme.InkPrimary;
                icoHost.Child = UiTheme.CreateVectorIcon("copy", UiTheme.InkPrimary, 11.5);
            }
        };
        chip.MouseLeave += (_, _) =>
        {
            chip.Background = Brushes.Transparent;
            chip.BorderBrush = Brushes.Transparent;
            if (!copied)
            {
                tb.Foreground = UiTheme.InkMuted;
                icoHost.Child = UiTheme.CreateVectorIcon("copy", UiTheme.InkMuted, 11.5);
            }
        };
        chip.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            try { Clipboard.SetText(textToCopy ?? ""); } catch { }
            copied = true;
            tb.Text = "已复制";
            tb.Foreground = UiTheme.Lagoon;
            icoHost.Child = UiTheme.CreateVectorIcon("check", UiTheme.Lagoon, 11.5);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                copied = false;
                tb.Text = label;
                tb.Foreground = UiTheme.InkMuted;
                icoHost.Child = UiTheme.CreateVectorIcon("copy", UiTheme.InkMuted, 11.5);
            };
            timer.Start();
        };
        return chip;
    }

    private bool PromptEnableCloudToolsContinuation()
    {
        bool ok = StarryDialogChrome.Confirm(
            this,
            "延续本机工具上下文",
            "这个会话上一轮开过「电脑操控」或本机工具，历史记录里带有本机目录结果。\n\n是否允许本轮继续携带这段上下文（自动打开「允许云端回传本机结果」），并立即发送？",
            confirmLabel: "允许并立即发送",
            isDanger: false);
        if (!ok) return false;
        _cloudToolsCheck.IsChecked = true;
        UpdateScopeUi();
        return true;
    }

    private async Task RegenerateRunAsync(JsonObject sourceRun, bool retriedWithAuth = false)
    {
        if (CurrentView == "machine") return;
        if (_currentRun?["status"]?.GetValue<string>() == "running")
        {
            ShowNotice("当前回复正在进行中，稍等片刻再重新回答哦。");
            return;
        }
        ShowNotice("");
        try
        {
            string prompt = sourceRun["prompt"]?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(prompt)) return;
            string mode = sourceRun["mode"]?.GetValue<string>() ?? (CurrentView.StartsWith("group:") ? "group" : "chat");
            string roleId = sourceRun["roles"]?.AsArray()?.FirstOrDefault()?.GetValue<string>()
                ?? (CurrentView.StartsWith("role:") ? CurrentView[5..] : "lead");
            string? prevId = sourceRun["previous"]?.GetValue<string>();
            string runtime = sourceRun["runtime"]?.GetValue<string>() ?? "configured";

            var payload = new JsonObject
            {
                ["request_id"] = "req_" + Guid.NewGuid().ToString("N"),
                ["mode"] = mode,
                ["room"] = CurrentView,
                ["role"] = roleId,
                ["session"] = CurrentSession,
                ["epoch"] = CurrentEpoch,
                ["runtime"] = runtime,
                ["local"] = _localModelCheck.IsChecked == true,
                ["allow_cloud_tools"] = _cloudToolsCheck.IsChecked == true || _computerUseEnabled,
                ["allow_workspace_edits"] = _allowEditsCheck.IsChecked == true || _computerUseEnabled,
                ["web_search"] = _webSearchEnabled && _localModelCheck.IsChecked != true,
                ["computer_use"] = _computerUseEnabled,
                ["lead_routing"] = CurrentView == "role:lead" && mode == "chat",
                ["prompt"] = prompt,
            };
            if (sourceRun["attachments"] is JsonArray srcAtts && srcAtts.Count > 0)
            {
                var ids = new JsonArray();
                foreach (var a in srcAtts.OfType<JsonObject>())
                {
                    string aid = a["id"]?.GetValue<string>() ?? "";
                    if (!string.IsNullOrEmpty(aid)) ids.Add(aid);
                }
                if (ids.Count > 0) payload["attachments"] = ids;
            }
            if (!string.IsNullOrEmpty(prevId) && mode is "chat" or "group" or "fanout")
            {
                payload["previous"] = prevId;
            }

            _starfield.TriggerWarp(1.0);
            var res = await Engine.PostAsync("/api/runs", payload);
            string runId = res["id"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrEmpty(runId))
            {
                if (_streamFinalizing && _streamRunId != null) FinalizeActiveStreamCardInPlace();
                var created = await Engine.GetAsync($"/api/run?id={Uri.EscapeDataString(runId)}");
                _justSentRunId = runId;
                _conversationRuns.Add(created);
                _currentRun = created;
                _pollTimer.Interval = TimeSpan.FromMilliseconds(100);
                RenderMessages();
                UpdateSendEnabled();
            }
            if (_currentRun?["status"]?.GetValue<string>() is not ("running" or "waiting_pc"))
            {
                await RefreshSidebarAsync();
            }
        }
        catch (Exception ex) when (!retriedWithAuth && ex.Message.Contains("上一回合包含本机工具结果"))
        {
            if (PromptEnableCloudToolsContinuation())
            {
                await RegenerateRunAsync(sourceRun, retriedWithAuth: true);
            }
        }
        catch (Exception ex)
        {
            ShowNotice(ex.Message);
        }
    }

    private async Task PollLiveUpdatesAsync()
    {
        if (_pollInFlight) return;
        _pollInFlight = true;
        try
        {
            bool roomHasActive = _conversationRuns.Any(r => r["status"]?.GetValue<string>() is "running" or "waiting_pc");
            bool anyRunning = roomHasActive
                || _currentRun?["status"]?.GetValue<string>() is "running" or "waiting_pc"
                || _activeRuns.Count > 0;

            // 正在流式输出时切换到 100ms 极速就地轮询，且暂停左侧栏整表刷新避免闪烁；空闲回落 1300ms 省资源
            if (roomHasActive)
            {
                if (_pollTimer.Interval.TotalMilliseconds > 150) _pollTimer.Interval = TimeSpan.FromMilliseconds(100);
            }
            else
            {
                if (_pollTimer.Interval.TotalMilliseconds < 1000) _pollTimer.Interval = TimeSpan.FromMilliseconds(1300);
                await RefreshSidebarAsync();
            }

            if (anyRunning)
            {
                bool justFinished = false;
                for (int i = 0; i < _conversationRuns.Count; i++)
                {
                    string st = _conversationRuns[i]["status"]?.GetValue<string>() ?? "";
                    if (st is "running" or "waiting_pc")
                    {
                        string rid = _conversationRuns[i]["id"]!.GetValue<string>();
                        var updated = await Engine.GetAsync($"/api/run?id={Uri.EscapeDataString(rid)}");
                        _conversationRuns[i] = updated;
                        if (updated["status"]?.GetValue<string>() is not ("running" or "waiting_pc"))
                        {
                            justFinished = true;
                        }
                    }
                }
                _currentRun = _conversationRuns.LastOrDefault();
                RenderMessages();
                RenderQueueBar();
                UpdateSendEnabled();
                if (justFinished)
                {
                    _pollTimer.Interval = TimeSpan.FromMilliseconds(_queuedByConv.Count > 0 ? 180 : 1300);
                    await RefreshSidebarAsync();
                }
            }

            if (_queuedByConv.Count > 0)
            {
                await TryFlushQueuedMessagesAsync();
            }
        }
        catch { }
        finally
        {
            _pollInFlight = false;
        }
    }

    private async Task ChangeSessionAsync(string action)
    {
        if (CurrentView == "machine") return;
        try
        {
            var res = await Engine.PostAsync("/api/sessions", new JsonObject
            {
                ["action"] = action,
                ["room"] = CurrentView,
                ["session"] = CurrentSession,
                ["epoch"] = CurrentEpoch,
            });
            if (action == "reset")
            {
                _queuedByConv.Remove(CurrentConvKey());
                RenderQueueBar();
            }
            string nextSess = res["session"]?.GetValue<string>() ?? CurrentSession;
            await OpenConversationAsync(CurrentView, nextSess);
        }
        catch (Exception ex) { ShowNotice(ex.Message); }
    }

    public async Task DeleteSessionAsync(string targetSessionId, bool skipConfirm = false)
    {
        if (CurrentView == "machine" || string.IsNullOrWhiteSpace(targetSessionId)) return;
        try
        {
            var targetMeta = _currentSessionsList.OfType<JsonObject>()
                .FirstOrDefault(s => s["id"]?.GetValue<string>() == targetSessionId);
            bool hasMessages = targetMeta?["has_messages"]?.GetValue<bool>()
                ?? (targetSessionId == CurrentSession && _conversationRuns.Count > 0);
            string sessTitle = targetMeta?["title"]?.GetValue<string>() ?? "此会话";

            if (hasMessages && !skipConfirm)
            {
                _sessionPopup.IsOpen = false;
                bool ok = StarryDialogChrome.Confirm(
                    this,
                    "确认删除会话",
                    $"确定要删除会话「{sessTitle}」及其全部聊天记录吗？\n删除后无法恢复；若该会话曾同步至接力服务器，云端副本也将一并清除。");
                if (!ok) return;
            }

            bool deletingCurrent = targetSessionId == CurrentSession;
            var res = await Engine.PostAsync("/api/sessions", new JsonObject
            {
                ["action"] = "delete",
                ["room"] = CurrentView,
                ["session"] = targetSessionId,
            });
            _drafts.Remove(CurrentView + "::" + targetSessionId);
            _queuedByConv.Remove(CurrentView + "::" + targetSessionId);

            if (deletingCurrent)
            {
                _sessionPopup.IsOpen = false;
                string nextSess = res["session"]?.GetValue<string>() ?? "main";
                await OpenConversationAsync(CurrentView, nextSess);
            }
            else if (res["sessions"] is JsonArray updatedSessions)
            {
                ApplySessionsDropdown(updatedSessions);
            }
            else
            {
                await OpenConversationAsync(CurrentView, CurrentSession);
            }
            await RefreshSidebarAsync();
        }
        catch (Exception ex) { ShowNotice(ex.Message); }
    }

    private async Task ToggleSessionLocalOnlyAsync(bool flag)
    {
        if (CurrentView == "machine") return;
        try
        {
            await Engine.PostAsync("/api/sessions", new JsonObject
            {
                ["action"] = "local_only",
                ["room"] = CurrentView,
                ["session"] = CurrentSession,
                ["local_only"] = flag,
            });
            var roomData = await Engine.GetAsync($"/api/runs?room={Uri.EscapeDataString(CurrentView)}&session={Uri.EscapeDataString(CurrentSession)}");
            ApplySessionsDropdown(roomData["sessions"]?.AsArray() ?? new JsonArray());
            UpdateScopeUi();
        }
        catch (Exception ex)
        {
            _sessionLocalCheck.IsChecked = !flag;
            ShowNotice(ex.Message);
        }
    }

    private async Task SubmitApprovalAsync(string runId, string approvalId, bool allow, bool approveAll = false)
    {
        try
        {
            await Engine.PostAsync("/api/approval", new JsonObject
            {
                ["run"] = runId,
                ["id"] = approvalId,
                ["allow"] = allow,
                ["approve_all"] = approveAll,
            });
            await PollLiveUpdatesAsync();
        }
        catch (Exception ex) { ShowNotice(ex.Message); }
    }

    private async Task CancelCurrentRunAsync()
    {
        string? rid = _currentRun?["id"]?.GetValue<string>();
        if (string.IsNullOrEmpty(rid)) return;
        try
        {
            await Engine.PostAsync("/api/cancel", new JsonObject { ["run"] = rid });
            ShowNotice("⏹ 已发送急停指令，正在停止当前任务…");
            await PollLiveUpdatesAsync();
        }
        catch (Exception ex) { ShowNotice(ex.Message); }
    }

    private async Task ChooseWorkspaceFolderAsync()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "选择本机工作目录",
            InitialDirectory = Directory.Exists(_workspacePath) ? _workspacePath : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                var res = await Engine.PostAsync("/api/desktop", new JsonObject
                {
                    ["action"] = "workspace",
                    ["path"] = dlg.FolderName,
                });
                _workspacePath = res["workspace"]?.GetValue<string>() ?? dlg.FolderName;
                UpdateHeaderAndMentions();
                UpdateScopeUi();
            }
            catch (Exception ex) { ShowNotice(ex.Message); }
        }
    }

    private void UpdateLiveVoiceBar(bool active, string statusOrLine)
    {
        _liveVoiceBar.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        _voiceTopBtn.Content = active ? "🎙 通话中" : "📞 打电话";
        if (active && !string.IsNullOrWhiteSpace(statusOrLine))
        {
            _liveVoiceText.Text = statusOrLine;
        }
    }

    private void ShowModalWithDepth(Window dlg)
    {
        SpatialGlass.SetDepthRecede(_rootGrid, true);
        try { dlg.ShowDialog(); }
        finally { SpatialGlass.SetDepthRecede(_rootGrid, false); }
    }

    public void OpenQuickGuide()
    {
        var dlg = new QuickGuideDialog { Owner = this };
        ShowModalWithDepth(dlg);
        if (dlg.TryVoiceRequested)
        {
            _ = OpenVoiceStudioAsync();
        }
    }

    public async Task OpenVoiceStudioAsync()
    {
        bool firstCreate = VoiceWindow == null;
        if (VoiceWindow == null)
        {
            // Do NOT set Owner = this, so clicking MainWindow brings MainWindow to front freely without VoiceWindow blocking it!
            VoiceWindow = new VoiceStudioWindow(Engine, VoiceEngine, () => _roles, () => SetShellMode("pet"));
        }
        if (firstCreate || double.IsNaN(VoiceWindow.Left))
        {
            var work = SystemParameters.WorkArea;
            double targetLeft = IsVisible ? Left + ActualWidth - VoiceWindow.Width - 24 : work.Right - VoiceWindow.Width - 32;
            double targetTop = IsVisible ? Top + 52 : work.Top + 60;
            VoiceWindow.Left = Math.Clamp(targetLeft, work.Left + 12, Math.Max(work.Left + 12, work.Right - VoiceWindow.Width - 12));
            VoiceWindow.Top = Math.Clamp(targetTop, work.Top + 12, Math.Max(work.Top + 12, work.Bottom - VoiceWindow.Height - 12));
        }
        await VoiceWindow.RefreshStatusAsync();
        VoiceWindow.Show();
        VoiceWindow.Activate();
    }

    public void OpenRelayDialog()
    {
        var dlg = new RelayAndTabletDialog(Engine, async () => await RefreshSidebarAsync()) { Owner = this };
        ShowModalWithDepth(dlg);
    }

    private void OpenMemoryBook()
    {
        var dlg = new MemoryBookDialog(Engine);
        ShowModalWithDepth(dlg);
    }

    public void OpenExtensionsCenter(string tab = "mcp")
    {
        var dlg = new AgentExtensionsDialog(Engine, insertText =>
        {
            _promptInput.Text = string.IsNullOrWhiteSpace(_promptInput.Text)
                ? insertText
                : _promptInput.Text.TrimEnd() + " " + insertText;
            _promptInput.Focus();
            _promptInput.CaretIndex = _promptInput.Text.Length;
        }, initialTab: tab);
        ShowModalWithDepth(dlg);
    }

    public void OpenAutomationCenter()
    {
        var dlg = new AutomationCenterDialog(Engine, _roles);
        ShowModalWithDepth(dlg);
    }

    public void OpenSafetyCenter(string tab = "diff")
    {
        var dlg = new SafetyAndDiffDialog(Engine, initialTab: tab);
        ShowModalWithDepth(dlg);
    }

    public void OpenBrowserCenter()
    {
        var dlg = new BrowserAgentDialog(Engine);
        ShowModalWithDepth(dlg);
    }

    private async Task OpenContextRefMenuAsync(Button anchor)
    {
        var cm = new ContextMenu
        {
            Background = UiTheme.CardWhite,
            Foreground = UiTheme.InkPrimary,
            BorderBrush = UiTheme.LineStrong,
            MaxHeight = 420,
        };
        void AddInsertItem(string header, string token, Brush? fg = null)
        {
            var mi = new MenuItem { Header = header, Foreground = fg ?? UiTheme.InkPrimary };
            mi.Click += (_, _) =>
            {
                _promptInput.Text = string.IsNullOrWhiteSpace(_promptInput.Text)
                    ? token
                    : _promptInput.Text.TrimEnd() + " " + token;
                _promptInput.Focus();
                _promptInput.CaretIndex = _promptInput.Text.Length;
            };
            cm.Items.Add(mi);
        }

        try
        {
            var skData = await Engine.GetAsync("/api/agent-skills");
            var skills = skData["skills"]?.AsArray() ?? new JsonArray();
            if (skills.Count > 0)
            {
                cm.Items.Add(new MenuItem { Header = "—— 🧩 Skills 技能 SOP ——", IsEnabled = false, Foreground = UiTheme.InkMuted });
                foreach (var s in skills.OfType<JsonObject>().Take(8))
                {
                    string sid = s["id"]?.GetValue<string>() ?? "";
                    string sname = s["name"]?.GetValue<string>() ?? sid;
                    AddInsertItem($"/{sid}  ·  {sname}", $"/{sid} ", UiTheme.BrushHex("#C4B5FD"));
                }
            }

            cm.Items.Add(new Separator());
            AddInsertItem("📚 @kb:关键词  ·  检索本地知识库（RAG）", "@kb:", UiTheme.Lagoon);

            var wsData = await Engine.GetAsync("/api/workspace-files");
            var files = wsData["files"]?.AsArray() ?? new JsonArray();
            if (files.Count > 0)
            {
                cm.Items.Add(new Separator());
                cm.Items.Add(new MenuItem { Header = "—— 📂 当前工作区文件（点击引用） ——", IsEnabled = false, Foreground = UiTheme.InkMuted });
                foreach (var f in files.Take(16))
                {
                    string fp = f?.GetValue<string>() ?? "";
                    if (!string.IsNullOrEmpty(fp))
                    {
                        string tok = fp.Contains(' ') ? $"@\"{fp}\" " : $"@{fp} ";
                        AddInsertItem($"@{fp}", tok);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AddInsertItem("加载上下文清单失败：" + ex.Message, "", UiTheme.DangerText);
        }

        cm.PlacementTarget = anchor;
        cm.IsOpen = true;
    }

    private async Task PersistLastVoiceSummaryAsync()
    {
        var (durSec, lines) = VoiceEngine.ConsumeCallRecord();
        if (lines.Count == 0) return;
        try
        {
            var arr = new JsonArray();
            foreach (var (spk, txt) in lines)
            {
                arr.Add(new JsonObject { ["speaker"] = spk, ["text"] = txt });
            }
            var res = await Engine.PostAsync("/api/voice/summary", new JsonObject
            {
                ["duration_sec"] = durSec,
                ["lines"] = arr,
                ["room"] = "role:lead",
                ["save_memory"] = true,
            });
            if (res["saved"]?.GetValue<bool>() == true)
            {
                ShowNotice("📞 本次语音通话纪要已自动存入「总管」聊天记录！");
                await RefreshSidebarAsync();
                if (CurrentView == "role:lead")
                {
                    await OpenConversationAsync("role:lead", CurrentSession);
                }
            }
        }
        catch { }
    }

    private void OpenCharacterDossierDialog(JsonObject roleObj)
    {
        string rid = roleObj["id"]?.GetValue<string>() ?? "lead";
        string rName = roleObj["name"]?.GetValue<string>() ?? rid;
        string rDesc = roleObj["description"]?.GetValue<string>() ?? "";
        string rAv = roleObj["avatar"]?.GetValue<string>() ?? rid;
        string rProv = roleObj["provider"]?.GetValue<string>() ?? "";
        string rModel = roleObj["model"]?.GetValue<string>() ?? "";
        string rSys = roleObj["system"]?.GetValue<string>() ?? "";
        var skills = roleObj["skills"]?.AsArray() ?? new JsonArray();
        var tools = roleObj["tools"]?.AsArray() ?? new JsonArray();

        var win = new Window();
        var (_, body) = StarryDialogChrome.WrapWindow(win, $"🎭 {rName} · 角色档案卡", 560, 620);
        if (IsVisible) win.Owner = this;

        // 顶部 2.5D 头像与身份名片
        var heroDock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var miniCard = new LivingCharacterCard25D(rAv, rName, FriendlyRoleBadge(rid, roleObj), width: 146, height: 134, avatarSize: 60, compact: true)
        {
            Margin = new Thickness(0, 0, 14, 0),
        };
        DockPanel.SetDock(miniCard, Dock.Left);
        heroDock.Children.Add(miniCard);

        var metaStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        metaStack.Children.Add(new TextBlock
        {
            Text = rName,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = UiTheme.InkPrimary,
        });
        metaStack.Children.Add(new TextBlock
        {
            Text = rDesc,
            FontSize = 12.6,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19,
            Margin = new Thickness(0, 4, 0, 8),
        });
        var tagWrap = new WrapPanel();
        string provLabel = rProv == "opencode" ? "OpenCode Go" : rProv == "acp" ? "Antigravity" : rProv == "codex" ? "Codex" : rProv;
        var bModel = UiTheme.CreateBadge($"⚡ {provLabel} · {(string.IsNullOrEmpty(rModel) ? "默认模型" : rModel)}", UiTheme.SpruceSoft, UiTheme.Lagoon, UiTheme.BrushHex("#2C467A"));
        bModel.Margin = new Thickness(0, 0, 6, 4);
        tagWrap.Children.Add(bModel);
        var bTools = UiTheme.CreateBadge(
            tools.Count > 0 ? $"🧰 内置干活工具 ({tools.Count} 项) + 电脑操控" : "💬 专注对话与创意陪伴（可随时开联网/电脑操控）",
            UiTheme.CardSoft,
            UiTheme.InkSecondary,
            UiTheme.LineBorder);
        bTools.Margin = new Thickness(0, 0, 6, 4);
        tagWrap.Children.Add(bTools);
        metaStack.Children.Add(tagWrap);
        heroDock.Children.Add(metaStack);
        body.Children.Add(heroDock);

        // 专属技能卡区
        if (skills.Count > 0)
        {
            body.Children.Add(StarryDialogChrome.Label("✦ 拿手绝活与专属技能"));
            foreach (var sNode in skills)
            {
                string sText = sNode?.GetValue<string>()?.Trim() ?? "";
                if (string.IsNullOrEmpty(sText)) continue;
                body.Children.Add(new Border
                {
                    Background = UiTheme.CardWhite,
                    BorderBrush = UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    Child = new TextBlock
                    {
                        Text = "✦ " + sText,
                        FontSize = 12.3,
                        Foreground = UiTheme.InkPrimary,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 18.5,
                    },
                });
            }
        }

        // 完整性格人设档案正文
        body.Children.Add(StarryDialogChrome.Label("📜 完整角色卡与性格档案"));
        body.Children.Add(new Border
        {
            Background = UiTheme.CardWhite,
            BorderBrush = SpatialGlass.GlassRimBrush(54, 16),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 2, 0, 12),
            Child = UiTheme.CreateMarkdownElement(rSys, UiTheme.InkPrimary, 12.8),
        });

        // 底部按钮：直接开聊 + 编辑人设
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var editBtn = UiTheme.CreatePillButton("✏️ 编辑人设与模型");
        editBtn.Margin = new Thickness(0, 0, 8, 0);
        editBtn.Click += (_, _) =>
        {
            win.Close();
            OpenRoleEditor(false, false, rid);
        };
        var chatBtn = UiTheme.CreatePillButton($"💬 和 {rName} 聊天", primary: true);
        chatBtn.Click += async (_, _) =>
        {
            win.Close();
            await OpenConversationAsync("role:" + rid);
        };
        footer.Children.Add(editBtn);
        footer.Children.Add(chatBtn);
        body.Children.Add(footer);
        ShowModalWithDepth(win);
    }

    private void OpenRoleEditor(bool createNew, bool preferApiMode = false, string? overrideRoleId = null)
    {
        string? curRole = !string.IsNullOrEmpty(overrideRoleId)
            ? overrideRoleId
            : (CurrentView.StartsWith("role:") ? CurrentView[5..] : "lead");
        var dlg = new RoleEditorDialog(Engine, _roles, _providers, curRole, createNew, _apiPresets, preferApiMode) { Owner = this };
        ShowModalWithDepth(dlg);
        if (dlg.UpdatedRoles != null)
        {
            _roles = dlg.UpdatedRoles;
            PopulateDispatchRoleCombo();
            UpdateHeaderAndMentions();
            RenderContacts();
        }
    }

    private void OpenGroupEditor(JsonObject? existing)
    {
        var dlg = new GroupEditorDialog(Engine, _roles, existing) { Owner = this };
        ShowModalWithDepth(dlg);
        if (dlg.AskLeadRequested)
        {
            _ = OpenConversationAsync("role:lead").ContinueWith(_ => Dispatcher.Invoke(() =>
            {
                _promptInput.Text = "请按我的目标挑合适的成员建一个群：";
                _promptInput.Focus();
            }));
        }
        else if (dlg.SavedGroup != null)
        {
            string gid = dlg.SavedGroup["id"]?.GetValue<string>() ?? "";
            _ = RefreshSidebarAsync().ContinueWith(_ => Dispatcher.Invoke(async () =>
            {
                _directoryTab = "groups";
                UpdateDirectoryTabs();
                await OpenConversationAsync("group:" + gid);
            }));
        }
    }

    // =====================================================================
    // Helpers & Draft Memory
    // =====================================================================
    private void RememberDraft()
    {
        string key = CurrentView + "::" + CurrentSession;
        if (string.IsNullOrEmpty(_promptInput.Text)) _drafts.Remove(key);
        else _drafts[key] = _promptInput.Text;
    }

    private void RestoreDraft()
    {
        string key = CurrentView + "::" + CurrentSession;
        _promptInput.Text = _drafts.TryGetValue(key, out string? saved) ? saved : "";
        _promptPlaceholder.Visibility = string.IsNullOrEmpty(_promptInput.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowCrashNoticeForGuard(string msg) => ShowNotice(msg, "error");

    public void ShowNoticeForTest(string msg, string? tone = null) => ShowNotice(msg, tone);

    private void HideNoticeToast()
    {
        _toastTimer.Stop();
        _toastCard.Visibility = Visibility.Collapsed;
    }

    private void ShowNotice(string msg, string? tone = null)
    {
        if (string.IsNullOrWhiteSpace(msg))
        {
            HideNoticeToast();
            return;
        }
        string resolved = tone ?? (
            (msg.Contains("失败") || msg.Contains("错误") || msg.Contains("无法") || msg.Contains("异常") || msg.Contains("超时") || msg.Contains("崩溃") || msg.Contains("无效"))
                ? "error"
            : (msg.Contains("离线") || msg.Contains("超过") || msg.Contains("最多") || msg.Contains("请先") || msg.Contains("暂停"))
                ? "warning"
            : (msg.Contains("已保存") || msg.Contains("已完成") || msg.Contains("已记住") || msg.Contains("已切换") || msg.Contains("已复制"))
                ? "success"
            : "info"
        );

        (Brush bg, Brush border, Brush fg, Brush iconBg, string iconKey) = resolved switch
        {
            "error" => (UiTheme.BrushHex("#F22E1322"), UiTheme.BrushHex("#8E2E4E"), UiTheme.BrushHex("#FECDD3"), UiTheme.BrushHex("#4A1B31"), "alert"),
            "warning" => (UiTheme.BrushHex("#F22A2010"), UiTheme.BrushHex("#946E24"), UiTheme.BrushHex("#FDE68A"), UiTheme.BrushHex("#423112"), "alert"),
            "success" => (UiTheme.BrushHex("#F21C1948"), UiTheme.BrushHex("#6C5CE7"), UiTheme.BrushHex("#E0D7FF"), UiTheme.BrushHex("#2D2770"), "check"),
            _ => (UiTheme.BrushHex("#F2102244"), UiTheme.BrushHex("#3262A8"), UiTheme.BrushHex("#E0F2FE"), UiTheme.BrushHex("#173668"), "info"),
        };

        _toastCard.Background = bg;
        _toastCard.BorderBrush = border;
        _toastText.Text = msg;
        _toastText.Foreground = fg;
        _toastIconHost.Background = iconBg;
        _toastIconHost.Child = UiTheme.CreateVectorIcon(iconKey, fg, 12.5);
        _toastCard.Visibility = Visibility.Visible;
        UiMotion.SlideFadeIn(_toastCard, fromY: -10, fromX: 0, durationMs: 180);

        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private JsonObject? FindRole(string id) => _roles.OfType<JsonObject>().FirstOrDefault(r => r["id"]?.GetValue<string>() == id);
    private JsonObject? FindGroup(string id) => _groups.OfType<JsonObject>().FirstOrDefault(g => g["id"]?.GetValue<string>() == id);

    private string RoomDisplayName(string room)
    {
        if (room.StartsWith("role:")) return FindRole(room[5..])?["name"]?.GetValue<string>() ?? room[5..];
        if (room.StartsWith("group:")) return FindGroup(room[6..])?["name"]?.GetValue<string>() ?? "群聊";
        return room;
    }

    private string? LatestSnippetForRoom(string room)
    {
        var r = _recentRuns.OfType<JsonObject>().FirstOrDefault(x => x["room"]?.GetValue<string>() == room);
        if (r == null) return null;
        string s = r["last_message"]?.GetValue<string>() ?? r["snippet"]?.GetValue<string>() ?? r["prompt"]?.GetValue<string>() ?? "";
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }

    private string JsonSerializerSignature()
    {
        var sb = new StringBuilder();
        sb.Append(CurrentView).Append('|').Append(CurrentSession).Append('|').Append(CurrentEpoch);
        foreach (var r in _conversationRuns)
        {
            sb.Append('|').Append(r["id"]?.GetValue<string>())
              .Append(':').Append(r["status"]?.GetValue<string>())
              .Append(':').Append(r["events"]?.AsArray().Count ?? 0)
              .Append(':').Append(r["attachments"]?.AsArray().Count ?? 0)
              .Append(':').Append(r["approval"] != null)
              .Append(':').Append(r["result"]?.GetValue<string>()?.Length ?? 0)
              .Append(':').Append(r["error"]?.GetValue<string>()?.Length ?? 0)
              .Append(':').Append(r["live"]?.ToJsonString()?.Length ?? 0);
        }
        return sb.ToString();
    }

    // =====================================================================
    // Multimodal Attachments (Image Pick, Ctrl+V Screenshot, File Drag-Drop)
    // =====================================================================
    private async Task PickAndAttachFilesAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择要发给小伴的图片或文档",
            Multiselect = true,
            Filter = "图片与常用文档|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.docx;*.xlsx;*.pptx;*.pdf;*.txt;*.md;*.json;*.csv;*.py;*.js;*.ts;*.cs;*.java;*.html;*.css;*.xml;*.yaml;*.yml;*.log|" +
                     "图片文件 (*.png;*.jpg;*.webp;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|" +
                     "办公文档 (*.docx;*.xlsx;*.pptx;*.pdf)|*.docx;*.xlsx;*.pptx;*.pdf|" +
                     "所有文件 (*.*)|*.*",
        };
        if (dlg.ShowDialog(this) == true && dlg.FileNames.Length > 0)
        {
            await AttachFilesAsync(dlg.FileNames);
        }
    }

    private async Task AttachClipboardImageAsync()
    {
        try
        {
            var bmpSrc = Clipboard.GetImage();
            if (bmpSrc == null) return;
            BitmapSource prepared = bmpSrc;
            if (bmpSrc.PixelWidth > 2048 || bmpSrc.PixelHeight > 2048)
            {
                double scale = Math.Min(2048.0 / bmpSrc.PixelWidth, 2048.0 / bmpSrc.PixelHeight);
                prepared = new TransformedBitmap(bmpSrc, new ScaleTransform(scale, scale));
            }
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(prepared));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            byte[] pngBytes = ms.ToArray();
            string name = $"截图-{DateTime.Now:HHmmss}.png";
            await UploadAndStageAttachmentAsync(name, "image/png", pngBytes);
        }
        catch (Exception ex)
        {
            ShowNotice("粘贴截图失败：" + ex.Message);
        }
    }

    private async Task AttachFilesAsync(IEnumerable<string> paths)
    {
        ShowNotice("");
        foreach (string rawPath in paths)
        {
            if (_pendingAttachments.Count >= 4)
            {
                ShowNotice("每次最多同时附带 4 张图片或文档哦。");
                break;
            }
            if (!File.Exists(rawPath)) continue;
            try
            {
                string fileName = System.IO.Path.GetFileName(rawPath);
                string ext = System.IO.Path.GetExtension(rawPath).ToLowerInvariant();
                byte[] bytes = await File.ReadAllBytesAsync(rawPath);
                string mime = GuessMimeFromExt(ext);
                // 自动将 BMP 转为轻巧 PNG，避免不支持的位图格式
                if (ext == ".bmp")
                {
                    using var srcMs = new MemoryStream(bytes);
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = srcMs;
                    bmp.EndInit();
                    bmp.Freeze();
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    using var outMs = new MemoryStream();
                    enc.Save(outMs);
                    bytes = outMs.ToArray();
                    fileName = System.IO.Path.GetFileNameWithoutExtension(fileName) + ".png";
                    mime = "image/png";
                }
                await UploadAndStageAttachmentAsync(fileName, mime, bytes);
            }
            catch (Exception ex)
            {
                ShowNotice(ex.Message);
            }
        }
    }

    private async Task UploadAndStageAttachmentAsync(string fileName, string mime, byte[] bytes)
    {
        if (_pendingAttachments.Count >= 4)
        {
            ShowNotice("每次最多同时附带 4 张图片或文档哦。");
            return;
        }
        if (bytes.Length > 7_500_000)
        {
            ShowNotice($"「{fileName}」超过 7.5 MB 上限，请先压缩或裁剪后再发送。");
            return;
        }
        var meta = await Engine.UploadAttachmentAsync(fileName, mime, bytes);
        string id = meta["id"]?.GetValue<string>() ?? "";
        string kind = meta["kind"]?.GetValue<string>() ?? "text";
        string sizeLabel = meta["size_label"]?.GetValue<string>() ?? "";
        string note = meta["note"]?.GetValue<string>() ?? "";
        BitmapImage? thumb = null;
        if (kind == "image")
        {
            thumb = DecodeFrozenBitmap(bytes);
            if (thumb != null && !string.IsNullOrEmpty(id))
            {
                _attachmentImageCache[id] = thumb;
                _attachmentBytesCache[id] = bytes;
            }
        }
        _pendingAttachments.Add(new PendingAttachment(id, meta["name"]?.GetValue<string>() ?? fileName, kind, meta["mime"]?.GetValue<string>() ?? mime, sizeLabel, note, thumb, kind == "image" ? bytes : null));
        RenderPendingAttachments();
        UpdateSendEnabled();
        if (!string.IsNullOrEmpty(note))
        {
            ShowNotice(note);
        }
    }

    private void RenderPendingAttachments()
    {
        _attachmentsBar.Children.Clear();
        if (_pendingAttachments.Count == 0 || CurrentView == "machine")
        {
            _attachmentsBar.Visibility = Visibility.Collapsed;
            return;
        }
        _attachmentsBar.Visibility = Visibility.Visible;
        foreach (var item in _pendingAttachments.ToList())
        {
            if (item.Kind == "image" && item.Thumbnail != null)
            {
                var box = new Grid { Width = 58, Height = 58, Margin = new Thickness(0, 0, 8, 4), VerticalAlignment = VerticalAlignment.Center };
                var frame = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = new ImageBrush(item.Thumbnail) { Stretch = Stretch.UniformToFill },
                    BorderBrush = SpatialGlass.GlassRimBrush(105, 30),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = $"{item.Name} ({item.SizeLabel}) · 点我放大预览",
                };
                frame.MouseLeftButtonUp += (_, _) =>
                    ShowModalWithDepth(new ImagePreviewDialog(this, item.Name, item.SizeLabel, item.Thumbnail, item.RawBytes));
                box.Children.Add(frame);

                var removeBtn = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = new SolidColorBrush(Color.FromArgb(220, 14, 20, 44)),
                    BorderBrush = SpatialGlass.GlassRimBrush(110, 40),
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3, 3, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = "移除这张图片",
                    Child = new TextBlock
                    {
                        Text = "×",
                        FontSize = 11.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, -1, 0, 0),
                    },
                };
                removeBtn.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    _pendingAttachments.Remove(item);
                    RenderPendingAttachments();
                    UpdateSendEnabled();
                };
                box.Children.Add(removeBtn);
                _attachmentsBar.Children.Add(box);
            }
            else
            {
                var chip = new Border
                {
                    Background = SpatialGlass.IslandSurface(186, 160),
                    BorderBrush = SpatialGlass.GlassRimBrush(66, 20),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 6, 7, 6),
                    Margin = new Thickness(0, 0, 8, 4),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = string.IsNullOrEmpty(item.Note) ? $"{item.Name} · {item.SizeLabel}" : item.Note,
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new TextBlock
                {
                    Text = $"📄 {item.Name}",
                    FontSize = 12,
                    Foreground = UiTheme.InkPrimary,
                    MaxWidth = 190,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                row.Children.Add(new TextBlock
                {
                    Text = $" · {item.SizeLabel}",
                    FontSize = 11,
                    Foreground = UiTheme.InkMuted,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0),
                });
                var rm = new TextBlock
                {
                    Text = "×",
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = UiTheme.InkSecondary,
                    Cursor = Cursors.Hand,
                    Padding = new Thickness(3, 0, 3, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                rm.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    _pendingAttachments.Remove(item);
                    RenderPendingAttachments();
                    UpdateSendEnabled();
                };
                row.Children.Add(rm);
                chip.Child = row;
                _attachmentsBar.Children.Add(chip);
            }
        }
    }

    private async Task<BitmapImage?> LoadAttachmentImageToBorderAsync(string attId, Border? target)
    {
        if (_attachmentImageCache.TryGetValue(attId, out var existing))
        {
            if (target != null) target.Background = new ImageBrush(existing) { Stretch = Stretch.UniformToFill };
            return existing;
        }
        try
        {
            byte[] raw = await Engine.GetBytesAsync($"/api/attachment?id={Uri.EscapeDataString(attId)}&raw=1");
            var bmp = DecodeFrozenBitmap(raw);
            if (bmp != null)
            {
                _attachmentImageCache[attId] = bmp;
                _attachmentBytesCache[attId] = raw;
                if (target != null) target.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            }
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapImage? DecodeFrozenBitmap(byte[] raw)
    {
        try
        {
            using var ms = new MemoryStream(raw);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static string GuessMimeFromExt(string ext) => ext switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".pdf" => "application/pdf",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ".json" => "application/json",
        ".csv" => "text/csv",
        ".md" => "text/markdown",
        _ => "text/plain",
    };

    public void ResetStreamCountersForTest()
    {
        FullMessageRebuildCountForTest = 0;
        InPlaceStreamUpdateCountForTest = 0;
        TypewriterTickAdvanceCountForTest = 0;
    }

    public void SimulateStreamRunUpdateForTest(JsonObject fakeRun)
    {
        string rid = fakeRun["id"]?.GetValue<string>() ?? "sim_run_1";
        int idx = _conversationRuns.FindIndex(r => r["id"]?.GetValue<string>() == rid);
        if (idx >= 0) _conversationRuns[idx] = fakeRun;
        else _conversationRuns.Add(fakeRun);
        _currentRun = _conversationRuns.LastOrDefault();
        RenderMessages();
    }

    public async Task AttachFileForTestAsync(string filePath)
    {
        await AttachFilesAsync(new[] { filePath });
    }

    public async Task SetSearchForTestAsync(string query)
    {
        _searchBox.Text = query;
        await RunGlobalHistorySearchAsync(query);
    }

    // =====================================================================
    // Pure Native Windows Voice Input (WinMM 录音 -> /api/voice/transcribe)
    // =====================================================================
    private async Task ToggleVoiceInputAsync()
    {
        if (_voiceTranscribing) return;
        if (_micRecorder.IsRecording)
        {
            await StopAndTranscribeVoiceInputAsync(autoSend: false);
            return;
        }
        StartVoiceInput();
    }

    private void StartVoiceInput()
    {
        if (_voiceTranscribing || _micRecorder.IsRecording) return;
        if (VoiceEngine.IsCallActive)
        {
            ShowNotice("当前正在实时语音通话中，请先挂断或静音后再使用语音输入。", "warning");
            return;
        }
        try
        {
            _voiceSmoothLevel = 0;
            _micRecorder.Start();
        }
        catch (Exception ex)
        {
            ShowNotice(ex.Message, "error");
            return;
        }

        _voiceBar.Background = UiTheme.BrushHex("#D918153A");
        _voiceBar.BorderBrush = UiTheme.BrushHex("#9D3B8A");
        _voicePulseDot.Fill = UiTheme.BrushHex("#FB7185");
        _voicePulseDot.Opacity = 1.0;
        _voiceStatusText.Text = "正在聆听 · 00:00 · 说完点右侧转文字或按 Ctrl+M（Esc 取消）";
        _voiceCancelBtn.Visibility = Visibility.Visible;
        _voiceDoneBtn.Visibility = Visibility.Visible;
        _voiceSendBtn.Visibility = CurrentView == "machine" ? Visibility.Collapsed : Visibility.Visible;
        _voiceBar.Visibility = Visibility.Visible;
        UiMotion.SlideFadeIn(_voiceBar, fromY: 6, fromX: 0, durationMs: 150);

        _voiceInputBtn.Background = UiTheme.DangerSoft;
        _voiceInputBtn.BorderBrush = UiTheme.BrushHex("#9D3B8A");
        _voiceInputBtn.Content = UiTheme.CreateIconText("stop", "说完", UiTheme.BrushHex("#FDA4AF"), UiTheme.BrushHex("#FFE4E6"), 10, 12.1, FontWeights.SemiBold);
        UpdateVoiceWaveform(0.08);
    }

    private void CancelVoiceInput()
    {
        if (_voiceTranscribing) return;
        _micRecorder.Cancel();
        ResetVoiceInputUi();
        ShowNotice("已取消本次语音输入。", "info");
    }

    private void ResetVoiceInputUi()
    {
        _voiceTranscribing = false;
        _voiceSmoothLevel = 0;
        _voiceBar.Visibility = Visibility.Collapsed;
        _voiceInputBtn.IsEnabled = true;
        _voiceInputBtn.Background = UiTheme.CardWhite;
        _voiceInputBtn.BorderBrush = UiTheme.LineBorder;
        _voiceInputBtn.Content = UiTheme.CreateIconText("mic", "语音", UiTheme.Lagoon, UiTheme.InkPrimary, 12.8, 12.1, FontWeights.Medium);
    }

    private void UpdateVoiceWaveform(double rawLevel)
    {
        _voiceSmoothLevel = _voiceSmoothLevel * 0.45 + rawLevel * 0.55;
        double[] shape = { 0.36, 0.58, 0.82, 0.96, 1.0, 0.94, 0.78, 0.56, 0.34 };
        double tick = Environment.TickCount64 * 0.008;
        for (int i = 0; i < _voiceWaveBars.Length; i++)
        {
            double jitter = 0.78 + 0.22 * Math.Sin(tick + i * 1.15);
            double h = 4.0 + Math.Clamp(_voiceSmoothLevel * shape[i] * jitter, 0.0, 1.0) * 15.0;
            _voiceWaveBars[i].Height = h;
        }
    }

    private async Task StopAndTranscribeVoiceInputAsync(bool autoSend)
    {
        if (_voiceTranscribing || !_micRecorder.IsRecording) return;
        var (wavBytes, durSec, peakLevel) = _micRecorder.StopAndBuildWav();
        if (wavBytes.Length < 44 || durSec < 0.25)
        {
            ResetVoiceInputUi();
            ShowNotice("说话时间太短了，请多说一点再结束。", "warning");
            return;
        }
        if (peakLevel < 0.012)
        {
            ResetVoiceInputUi();
            ShowNotice("几乎没听到麦克风声音，请检查麦克风是否静音或换近一点再试。", "warning");
            return;
        }

        _voiceTranscribing = true;
        _voiceInputBtn.IsEnabled = false;
        _voiceInputBtn.Background = UiTheme.LagoonSoft;
        _voiceInputBtn.BorderBrush = UiTheme.BrushHex("#2C568D");
        _voiceInputBtn.Content = UiTheme.CreateIconText("mic", "识别中…", UiTheme.Lagoon, UiTheme.Lagoon, 12.5, 11.8, FontWeights.SemiBold);

        _voiceBar.Background = UiTheme.BrushHex("#D9112144");
        _voiceBar.BorderBrush = UiTheme.BrushHex("#2E5E99");
        _voicePulseDot.Fill = UiTheme.Lagoon;
        _voicePulseDot.Opacity = 1.0;
        _voiceStatusText.Text = $"⏳ 正在把 {durSec:F1} 秒语音转为文字…";
        _voiceCancelBtn.Visibility = Visibility.Collapsed;
        _voiceDoneBtn.Visibility = Visibility.Collapsed;
        _voiceSendBtn.Visibility = Visibility.Collapsed;
        UpdateVoiceWaveform(0.28);

        try
        {
            string b64 = Convert.ToBase64String(wavBytes);
            var res = await Engine.PostAsync("/api/voice/transcribe", new JsonObject
            {
                ["audio_b64"] = b64,
                ["lang"] = "zh",
            });
            string text = (res["text"]?.GetValue<string>() ?? "").Trim();
            string engName = res["engine"]?.GetValue<string>() ?? "语音识别";
            ResetVoiceInputUi();

            if (string.IsNullOrWhiteSpace(text))
            {
                ShowNotice("没有识别出清晰人声，请靠近麦克风再试一次。", "warning");
                return;
            }

            // 精准插入到输入框当前光标处（或末尾），不覆盖已有内容
            string existing = _promptInput.Text ?? "";
            int caret = Math.Clamp(_promptInput.CaretIndex, 0, existing.Length);
            string before = existing[..caret];
            string after = existing[caret..];
            string sep = (!string.IsNullOrEmpty(before) && !char.IsWhiteSpace(before[^1]) && before[^1] is not ('，' or '。' or '！' or '？' or '\n')) ? " " : "";
            string merged = before + sep + text + after;
            _promptInput.Text = merged;
            _promptInput.Focus();
            _promptInput.CaretIndex = before.Length + sep.Length + text.Length;
            _starfield.TriggerWarp(0.28);

            if (autoSend && CurrentView != "machine")
            {
                ShowNotice($"🎙 已识别并发送（{engName}）", "success");
                await SendCurrentAsync();
            }
            else
            {
                ShowNotice($"🎙 语音转文字完成（{engName}），按 Enter 即可发送。", "success");
            }
        }
        catch (Exception ex)
        {
            ResetVoiceInputUi();
            ShowNotice(ex.Message, "error");
        }
    }

    public void PreviewVoiceInputBarForTest(bool visible = true, double sampleLevel = 0.72)
    {
        if (!visible)
        {
            ResetVoiceInputUi();
            return;
        }
        _voiceBar.Background = UiTheme.BrushHex("#D918153A");
        _voiceBar.BorderBrush = UiTheme.BrushHex("#9D3B8A");
        _voicePulseDot.Fill = UiTheme.BrushHex("#FB7185");
        _voicePulseDot.Opacity = 1.0;
        _voiceStatusText.Text = "正在聆听 · 00:03 · 说完点右侧转文字或按 Ctrl+M（Esc 取消）";
        _voiceCancelBtn.Visibility = Visibility.Visible;
        _voiceDoneBtn.Visibility = Visibility.Visible;
        _voiceSendBtn.Visibility = Visibility.Visible;
        _voiceBar.Visibility = Visibility.Visible;
        _voiceInputBtn.Background = UiTheme.DangerSoft;
        _voiceInputBtn.BorderBrush = UiTheme.BrushHex("#9D3B8A");
        _voiceInputBtn.Content = UiTheme.CreateIconText("stop", "说完", UiTheme.BrushHex("#FDA4AF"), UiTheme.BrushHex("#FFE4E6"), 10, 12.1, FontWeights.SemiBold);
        _voiceSmoothLevel = sampleLevel;
        UpdateVoiceWaveform(sampleLevel);
    }

    // Exposed helper for automated native QA harness
    public void SetDraftTextForTest(string text)
    {
        _promptInput.Text = text;
        _promptInput.CaretIndex = text.Length;
    }
    public string GetDraftTextForTest() => _promptInput.Text;
    public void OpenDrawerForTest(string kind, bool showResult = true)
    {
        _detailRun = _currentRun;
        _drawerShowResult = showResult;
        SetDrawer(kind);
    }
    public IntPtr GetActiveHwnd()
    {
        Window target = ShellMode == "pet" ? Pet : (VoiceWindow?.IsVisible == true ? VoiceWindow : this);
        return new WindowInteropHelper(target).Handle;
    }
}
