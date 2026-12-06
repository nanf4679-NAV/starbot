using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace StarBot;

// =========================================================================
// 1. 扩展中心：外部 MCP 管理 + Skills 技能 SOP + 本地知识库（RAG）
// =========================================================================
public sealed class AgentExtensionsDialog : Window
{
    private readonly EngineClient _engine;
    private readonly Action<string>? _onInsertPrompt;
    private readonly StackPanel _contentHost = new();
    private readonly TextBlock _statusText;
    private readonly Button _tabMcp;
    private readonly Button _tabSkills;
    private readonly Button _tabKb;
    private string _activeTab = "mcp";

    public AgentExtensionsDialog(EngineClient engine, Action<string>? onInsertPrompt = null, string initialTab = "mcp")
    {
        _engine = engine;
        _onInsertPrompt = onInsertPrompt;
        _activeTab = initialTab;

        var (_, body) = StarryDialogChrome.WrapWindow(this, "🔌 Agent 扩展中心（MCP · Skills · 知识库）", 840, 680);

        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        _tabMcp = UiTheme.CreatePillButton("🔌 外部 MCP 服务", primary: true);
        _tabSkills = UiTheme.CreatePillButton("🧩 Skills 技能 SOP");
        _tabKb = UiTheme.CreatePillButton("📚 本地知识库（RAG）");
        _tabMcp.Margin = new Thickness(0, 0, 8, 0);
        _tabSkills.Margin = new Thickness(0, 0, 8, 0);
        _tabMcp.Click += async (_, _) => await SwitchTabAsync("mcp");
        _tabSkills.Click += async (_, _) => await SwitchTabAsync("skills");
        _tabKb.Click += async (_, _) => await SwitchTabAsync("kb");
        tabRow.Children.Add(_tabMcp);
        tabRow.Children.Add(_tabSkills);
        tabRow.Children.Add(_tabKb);
        body.Children.Add(tabRow);

        _statusText = new TextBlock
        {
            FontSize = 11.8,
            Foreground = UiTheme.Lagoon,
            Margin = new Thickness(2, 0, 2, 8),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        body.Children.Add(_statusText);

        var scroller = new ScrollViewer
        {
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _contentHost,
        };
        body.Children.Add(scroller);

        Loaded += async (_, _) => await SwitchTabAsync(_activeTab);
    }

    private void SetStatus(string msg, bool error = false)
    {
        _statusText.Text = msg;
        _statusText.Foreground = error ? UiTheme.DangerText : UiTheme.Lagoon;
        _statusText.Visibility = string.IsNullOrWhiteSpace(msg) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void StyleTabs()
    {
        void SetStyle(Button b, bool active)
        {
            b.Background = active ? UiTheme.NebulaGradient : UiTheme.CardSoft;
            b.Foreground = active ? Brushes.White : UiTheme.InkSecondary;
            b.BorderBrush = active ? UiTheme.BrushHex("#8F7EFF") : UiTheme.LineBorder;
        }
        SetStyle(_tabMcp, _activeTab == "mcp");
        SetStyle(_tabSkills, _activeTab == "skills");
        SetStyle(_tabKb, _activeTab == "kb");
    }

    public async Task SwitchTabAsync(string tab, bool keepStatus = false)
    {
        _activeTab = tab;
        StyleTabs();
        if (!keepStatus) SetStatus("");
        _contentHost.Children.Clear();
        try
        {
            if (tab == "mcp") await RenderMcpTabAsync();
            else if (tab == "skills") await RenderSkillsTabAsync();
            else await RenderKbTabAsync();
        }
        catch (Exception ex)
        {
            SetStatus("加载失败：" + ex.Message, error: true);
        }
    }

    private async Task RenderMcpTabAsync()
    {
        var data = await _engine.GetAsync("/api/mcp");
        var servers = data["servers"]?.AsArray() ?? new JsonArray();
        var templates = data["templates"]?.AsArray() ?? new JsonArray();

        _contentHost.Children.Add(new TextBlock
        {
            Text = "挂载任意外部 Stdio MCP Server（如 GitHub / Filesystem / SQLite / Fetch / 内部工具），启用后自动同步到 Antigravity ACP 与所有 API 角色工具链。",
            FontSize = 12,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        // 模板一键填充栏
        var tplPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        tplPanel.Children.Add(new TextBlock
        {
            Text = "常用模板：",
            FontSize = 11.5,
            Foreground = UiTheme.InkMuted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 4),
        });

        var nameBox = UiTheme.CreateInput("MCP 名称（如 GitHub / SQLite）");
        var cmdBox = UiTheme.CreateInput("启动命令（如 npx / uvx / python）");
        var argsBox = UiTheme.CreateInput("参数（空格分隔，如 -y @modelcontextprotocol/server-filesystem .）");
        var envBox = UiTheme.CreateInput("可选环境变量（每行 KEY=VALUE，留空跳过）", multiline: true);
        envBox.Height = 52;

        foreach (var t in templates.OfType<JsonObject>())
        {
            string tName = t["name"]?.GetValue<string>() ?? "";
            string tCmd = t["command"]?.GetValue<string>() ?? "";
            string tArgs = string.Join(" ", (t["args"]?.AsArray() ?? new JsonArray()).Select(x => x?.GetValue<string>() ?? ""));
            var envObj = t["env"]?.AsObject();
            string tEnv = envObj != null ? string.Join("\n", envObj.Select(kv => $"{kv.Key}={kv.Value?.GetValue<string>() ?? ""}")) : "";
            var btn = UiTheme.CreatePillButton("＋ " + tName, lagoon: true);
            btn.Padding = new Thickness(9, 3, 9, 3);
            btn.FontSize = 11.2;
            btn.Margin = new Thickness(0, 0, 6, 4);
            btn.Click += (_, _) =>
            {
                nameBox.Text = tName;
                cmdBox.Text = tCmd;
                argsBox.Text = tArgs;
                envBox.Text = tEnv;
                SetStatus($"已填入模板「{tName}」，确认路径/Token 后点击下方添加。");
            };
            tplPanel.Children.Add(btn);
        }
        _contentHost.Children.Add(tplPanel);

        // 新增 MCP 表单卡
        var formCard = new Border
        {
            Background = UiTheme.CardSoft,
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12),
        };
        var fStack = new StackPanel();
        var row1 = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(nameBox, 0);
        Grid.SetColumn(cmdBox, 2);
        row1.Children.Add(nameBox);
        row1.Children.Add(cmdBox);
        fStack.Children.Add(row1);
        argsBox.Margin = new Thickness(0, 0, 0, 6);
        envBox.Margin = new Thickness(0, 0, 0, 8);
        fStack.Children.Add(argsBox);
        fStack.Children.Add(envBox);

        var addBtn = UiTheme.CreatePillButton("＋ 添加并启用 MCP Server", primary: true);
        addBtn.HorizontalAlignment = HorizontalAlignment.Right;
        addBtn.Click += async (_, _) =>
        {
            try
            {
                var envMap = new JsonObject();
                foreach (var ln in envBox.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = ln.IndexOf('=');
                    if (eq > 0) envMap[ln[..eq].Trim()] = ln[(eq + 1)..].Trim();
                }
                await _engine.PostAsync("/api/mcp", new JsonObject
                {
                    ["action"] = "upsert",
                    ["name"] = nameBox.Text.Trim(),
                    ["command"] = cmdBox.Text.Trim(),
                    ["args"] = argsBox.Text.Trim(),
                    ["env"] = envMap,
                    ["enabled"] = true,
                });
                SetStatus("✓ 已保存 MCP Server，点击「探测工具」即可发现其全部可用工具。");
                await SwitchTabAsync("mcp", keepStatus: true);
            }
            catch (Exception ex) { SetStatus(ex.Message, error: true); }
        };
        fStack.Children.Add(addBtn);
        formCard.Child = fStack;
        _contentHost.Children.Add(formCard);

        if (servers.Count == 0)
        {
            _contentHost.Children.Add(new TextBlock
            {
                Text = "尚未挂载外部 MCP Server（内置 dsv4.1 高并发子代理 MCP 已自动启用，无需手动配置）。",
                FontSize = 12,
                Foreground = UiTheme.InkMuted,
                Margin = new Thickness(4, 4, 4, 8),
            });
            return;
        }

        foreach (var s in servers.OfType<JsonObject>())
        {
            string sid = s["id"]?.GetValue<string>() ?? "";
            string sname = s["name"]?.GetValue<string>() ?? sid;
            bool enabled = s["enabled"]?.GetValue<bool>() ?? true;
            string cmdLine = $"{s["command"]?.GetValue<string>()} {string.Join(" ", (s["args"]?.AsArray() ?? new JsonArray()).Select(x => x?.GetValue<string>() ?? ""))}";
            int toolCnt = s["cached_tools"]?.AsArray()?.Count ?? 0;
            string lastErr = s["last_error"]?.GetValue<string>() ?? "";

            var itemCard = new Border
            {
                Background = UiTheme.CardWhite,
                BorderBrush = enabled ? UiTheme.BrushHex("#4E4296") : UiTheme.LineBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
            };
            var dock = new DockPanel();
            var rightActs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var chk = new CheckBox { Content = "启用", IsChecked = enabled, Foreground = UiTheme.InkSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            chk.Click += async (_, _) =>
            {
                try
                {
                    await _engine.PostAsync("/api/mcp", new JsonObject { ["action"] = "toggle", ["id"] = sid, ["enabled"] = chk.IsChecked == true });
                    await SwitchTabAsync("mcp");
                }
                catch (Exception ex) { SetStatus(ex.Message, error: true); }
            };
            var probeBtn = UiTheme.CreatePillButton("探测工具", lagoon: true);
            probeBtn.Padding = new Thickness(9, 3, 9, 3);
            probeBtn.Margin = new Thickness(0, 0, 6, 0);
            probeBtn.Click += async (_, _) =>
            {
                SetStatus($"正在连接并探测 MCP「{sname}」的工具列表…");
                try
                {
                    var pr = await _engine.PostAsync("/api/mcp", new JsonObject { ["action"] = "probe", ["id"] = sid });
                    int n = pr["tools"]?.AsArray()?.Count ?? 0;
                    SetStatus($"✓ 探测成功：发现 {n} 个可用 MCP 工具，已自动接入所有角色工具链。");
                    await SwitchTabAsync("mcp", keepStatus: true);
                }
                catch (Exception ex) { SetStatus(ex.Message, error: true); }
            };
            var delBtn = UiTheme.CreatePillButton("删除", danger: true);
            delBtn.Padding = new Thickness(8, 3, 8, 3);
            delBtn.Click += async (_, _) =>
            {
                await _engine.PostAsync("/api/mcp", new JsonObject { ["action"] = "delete", ["id"] = sid });
                await SwitchTabAsync("mcp");
            };
            rightActs.Children.Add(chk);
            rightActs.Children.Add(probeBtn);
            rightActs.Children.Add(delBtn);
            DockPanel.SetDock(rightActs, Dock.Right);
            dock.Children.Add(rightActs);

            var leftInfo = new StackPanel();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock { Text = sname, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, Margin = new Thickness(0, 0, 8, 0) });
            titleRow.Children.Add(UiTheme.CreateBadge(toolCnt > 0 ? $"已发现 {toolCnt} 个工具" : "未探测", UiTheme.SpruceSoft, toolCnt > 0 ? UiTheme.Lagoon : UiTheme.InkMuted));
            leftInfo.Children.Add(titleRow);
            leftInfo.Children.Add(new TextBlock { Text = cmdLine, FontFamily = UiTheme.MonoFont, FontSize = 11, Foreground = UiTheme.InkMuted, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(lastErr))
            {
                leftInfo.Children.Add(new TextBlock { Text = "最近错误：" + lastErr, FontSize = 11, Foreground = UiTheme.DangerText, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            }
            dock.Children.Add(leftInfo);
            itemCard.Child = dock;
            _contentHost.Children.Add(itemCard);
        }
    }

    private async Task RenderSkillsTabAsync()
    {
        var data = await _engine.GetAsync("/api/agent-skills");
        var skills = data["skills"]?.AsArray() ?? new JsonArray();

        _contentHost.Children.Add(new TextBlock
        {
            Text = "将高频工作流沉淀为标准化技能 SOP：聊天中输入 /技能ID（如 /code-review）自动加载，也可勾选「常驻」让每次任务默认遵循。",
            FontSize = 12,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        // 新建自定义技能卡片
        var formCard = new Border
        {
            Background = UiTheme.CardSoft,
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12),
        };
        var fs = new StackPanel();
        var r1 = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var idBox = UiTheme.CreateInput("短命令 ID（如 weekly-report）");
        var nameBox = UiTheme.CreateInput("技能名称（如 周报提纯 SOP）");
        Grid.SetColumn(idBox, 0);
        Grid.SetColumn(nameBox, 2);
        r1.Children.Add(idBox);
        r1.Children.Add(nameBox);
        var promptBox = UiTheme.CreateInput("填写完整 SOP 执行指令（每次输入 /短命令 时自动注入给 Agent）…", multiline: true);
        promptBox.Height = 68;
        promptBox.Margin = new Thickness(0, 0, 0, 8);
        var saveBtn = UiTheme.CreatePillButton("＋ 保存自定义技能", primary: true);
        saveBtn.HorizontalAlignment = HorizontalAlignment.Right;
        saveBtn.Click += async (_, _) =>
        {
            try
            {
                await _engine.PostAsync("/api/agent-skills", new JsonObject
                {
                    ["action"] = "upsert",
                    ["id"] = idBox.Text.Trim(),
                    ["name"] = nameBox.Text.Trim(),
                    ["description"] = "用户自定义 SOP 技能",
                    ["prompt"] = promptBox.Text.Trim(),
                });
                SetStatus("✓ 已保存自定义技能 SOP。");
                await SwitchTabAsync("skills", keepStatus: true);
            }
            catch (Exception ex) { SetStatus(ex.Message, error: true); }
        };
        fs.Children.Add(r1);
        fs.Children.Add(promptBox);
        fs.Children.Add(saveBtn);
        formCard.Child = fs;
        _contentHost.Children.Add(formCard);

        foreach (var sk in skills.OfType<JsonObject>())
        {
            string sid = sk["id"]?.GetValue<string>() ?? "";
            string sname = sk["name"]?.GetValue<string>() ?? sid;
            string sdesc = sk["description"]?.GetValue<string>() ?? "";
            bool alwaysOn = sk["always_on"]?.GetValue<bool>() ?? false;
            bool builtin = sk["builtin"]?.GetValue<bool>() ?? false;

            var card = new Border
            {
                Background = UiTheme.CardWhite,
                BorderBrush = alwaysOn ? UiTheme.BrushHex("#6D5DFB") : UiTheme.LineBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 7),
            };
            var dock = new DockPanel();
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var chk = new CheckBox { Content = "常驻", IsChecked = alwaysOn, Foreground = UiTheme.InkSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            chk.Click += async (_, _) =>
            {
                await _engine.PostAsync("/api/agent-skills", new JsonObject { ["action"] = "toggle", ["id"] = sid, ["always_on"] = chk.IsChecked == true });
                await SwitchTabAsync("skills");
            };
            acts.Children.Add(chk);
            if (_onInsertPrompt != null)
            {
                var useBtn = UiTheme.CreatePillButton("插入 /" + sid, lagoon: true);
                useBtn.Padding = new Thickness(9, 3, 9, 3);
                useBtn.Margin = new Thickness(0, 0, 6, 0);
                useBtn.Click += (_, _) =>
                {
                    _onInsertPrompt($"/{sid} ");
                    Close();
                };
                acts.Children.Add(useBtn);
            }
            if (!builtin)
            {
                var delBtn = UiTheme.CreatePillButton("删除", danger: true);
                delBtn.Padding = new Thickness(8, 3, 8, 3);
                delBtn.Click += async (_, _) =>
                {
                    await _engine.PostAsync("/api/agent-skills", new JsonObject { ["action"] = "delete", ["id"] = sid });
                    await SwitchTabAsync("skills");
                };
                acts.Children.Add(delBtn);
            }
            DockPanel.SetDock(acts, Dock.Right);
            dock.Children.Add(acts);

            var info = new StackPanel();
            var tr = new StackPanel { Orientation = Orientation.Horizontal };
            tr.Children.Add(UiTheme.CreateBadge("/" + sid, UiTheme.SpruceSoft, UiTheme.Lagoon));
            tr.Children.Add(new TextBlock { Text = sname, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            info.Children.Add(tr);
            info.Children.Add(new TextBlock { Text = sdesc, FontSize = 11.4, Foreground = UiTheme.InkSecondary, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            dock.Children.Add(info);
            card.Child = dock;
            _contentHost.Children.Add(card);
        }
    }

    private async Task RenderKbTabAsync()
    {
        var data = await _engine.GetAsync("/api/knowledge");
        var sources = data["sources"]?.AsArray() ?? new JsonArray();

        _contentHost.Children.Add(new TextBlock
        {
            Text = "基于本机 SQLite FTS5 建立离线文档与代码全文索引（支持 PDF / Word / Excel / Markdown / 源码）。建库后 Agent 可自动调用 knowledge_search，也可在聊天中输入 @kb:关键词 精准召回。",
            FontSize = 12,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var addDirBtn = UiTheme.CreatePillButton("＋ 添加本地文件夹建库…", primary: true);
        addDirBtn.Click += async (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = "选择要加入本地知识库（RAG）的目录" };
            if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
            {
                SetStatus("正在扫描并建立 SQLite FTS5 本地全文索引…");
                try
                {
                    var res = await _engine.PostAsync("/api/knowledge", new JsonObject { ["action"] = "add", ["path"] = dlg.FolderName });
                    var st = res["stats"]?.AsObject();
                    SetStatus($"✓ 索引完成：{st?["files"]?.GetValue<int>() ?? 0} 个文件，{st?["chunks"]?.GetValue<int>() ?? 0} 个检索片段。");
                    await SwitchTabAsync("kb", keepStatus: true);
                }
                catch (Exception ex) { SetStatus(ex.Message, error: true); }
            }
        };
        var reindexAllBtn = UiTheme.CreatePillButton("↻ 全部增量更新", lagoon: true);
        reindexAllBtn.Margin = new Thickness(8, 0, 0, 0);
        reindexAllBtn.Click += async (_, _) =>
        {
            SetStatus("正在增量刷新全部知识库目录…");
            var res = await _engine.PostAsync("/api/knowledge", new JsonObject { ["action"] = "reindex" });
            var st = res["stats"]?.AsObject();
            SetStatus($"✓ 增量刷新完成：共 {st?["files"]?.GetValue<int>() ?? 0} 个文件 / {st?["chunks"]?.GetValue<int>() ?? 0} 个片段。");
            await SwitchTabAsync("kb", keepStatus: true);
        };
        var leftBtns = new StackPanel { Orientation = Orientation.Horizontal };
        leftBtns.Children.Add(addDirBtn);
        leftBtns.Children.Add(reindexAllBtn);
        topBar.Children.Add(leftBtns);
        _contentHost.Children.Add(topBar);

        foreach (var src in sources.OfType<JsonObject>())
        {
            string sid = src["id"]?.GetValue<string>() ?? "";
            string sname = src["name"]?.GetValue<string>() ?? "";
            string spath = src["path"]?.GetValue<string>() ?? "";
            int fc = src["file_count"]?.GetValue<int>() ?? 0;
            int cc = src["chunk_count"]?.GetValue<int>() ?? 0;

            var card = new Border
            {
                Background = UiTheme.CardWhite,
                BorderBrush = UiTheme.LineBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 7),
            };
            var dock = new DockPanel();
            var delBtn = UiTheme.CreatePillButton("移除", danger: true);
            delBtn.Padding = new Thickness(8, 3, 8, 3);
            delBtn.VerticalAlignment = VerticalAlignment.Center;
            delBtn.Click += async (_, _) =>
            {
                await _engine.PostAsync("/api/knowledge", new JsonObject { ["action"] = "remove", ["id"] = sid });
                await SwitchTabAsync("kb");
            };
            DockPanel.SetDock(delBtn, Dock.Right);
            dock.Children.Add(delBtn);

            var inf = new StackPanel();
            var tr = new StackPanel { Orientation = Orientation.Horizontal };
            tr.Children.Add(new TextBlock { Text = "📁 " + sname, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, Margin = new Thickness(0, 0, 8, 0) });
            tr.Children.Add(UiTheme.CreateBadge($"{fc} 文件 · {cc} 片段", UiTheme.SpruceSoft, UiTheme.Lagoon));
            inf.Children.Add(tr);
            inf.Children.Add(new TextBlock { Text = spath, FontFamily = UiTheme.MonoFont, FontSize = 11, Foreground = UiTheme.InkMuted, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            dock.Children.Add(inf);
            card.Child = dock;
            _contentHost.Children.Add(card);
        }

        // 在线检索测试栏
        var searchBox = UiTheme.CreateInput("测试检索知识库关键词（如：权限、架构、合同条款）…");
        var searchBtn = UiTheme.CreatePillButton("🔍 测试召回", lagoon: true);
        searchBtn.Margin = new Thickness(8, 0, 0, 0);
        var hitsStack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        searchBtn.Click += async (_, _) =>
        {
            hitsStack.Children.Clear();
            string q = searchBox.Text.Trim();
            if (string.IsNullOrEmpty(q)) return;
            var res = await _engine.PostAsync("/api/knowledge", new JsonObject { ["action"] = "search", ["query"] = q, ["top_k"] = 5 });
            var hits = res["hits"]?.AsArray() ?? new JsonArray();
            if (hits.Count == 0)
            {
                hitsStack.Children.Add(new TextBlock { Text = "未检索到匹配片段。", FontSize = 11.5, Foreground = UiTheme.InkMuted });
                return;
            }
            foreach (var h in hits.OfType<JsonObject>())
            {
                var hb = new Border
                {
                    Background = UiTheme.CardSoft,
                    BorderBrush = UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 6),
                };
                var hs = new StackPanel();
                hs.Children.Add(new TextBlock { Text = $"{h["source"]?.GetValue<string>()} / {h["rel_path"]?.GetValue<string>()}", FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.Lagoon });
                hs.Children.Add(new TextBlock { Text = h["content"]?.GetValue<string>() ?? "", FontSize = 11.4, Foreground = UiTheme.InkSecondary, TextWrapping = TextWrapping.Wrap, MaxHeight = 68, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) });
                hb.Child = hs;
                hitsStack.Children.Add(hb);
            }
        };
        var sDock = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(searchBtn, Dock.Right);
        sDock.Children.Add(searchBtn);
        sDock.Children.Add(searchBox);
        _contentHost.Children.Add(sDock);
        _contentHost.Children.Add(hitsStack);
    }
}

// =========================================================================
// 2. 定时自动化与文件夹监听值守中心
// =========================================================================
public sealed class AutomationCenterDialog : Window
{
    private readonly EngineClient _engine;
    private readonly JsonArray _roles;
    private readonly StackPanel _jobsHost = new();
    private readonly TextBlock _statusText;

    public AutomationCenterDialog(EngineClient engine, JsonArray roles)
    {
        _engine = engine;
        _roles = roles;
        var (_, body) = StarryDialogChrome.WrapWindow(this, "⏰ 自动化调度与后台值守中心", 840, 680);

        body.Children.Add(new TextBlock
        {
            Text = "让 Agent 定时值守或监听本机文件夹：支持每日定时出简报、按间隔巡检、5 段 Cron、以及「目录新增 PDF/文档自动分析入档」。",
            FontSize = 12,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        _statusText = new TextBlock { FontSize = 11.8, Foreground = UiTheme.Lagoon, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
        body.Children.Add(_statusText);

        // 新建自动化任务卡
        var formCard = new Border
        {
            Background = UiTheme.CardSoft,
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12),
        };
        var fs = new StackPanel();

        var r1 = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });

        var nameBox = UiTheme.CreateInput("任务名称（如 每日早间 AI 简报 / 发票目录监听）");
        var triggerCombo = new ComboBox { Padding = new Thickness(8, 5, 8, 5) };
        triggerCombo.Items.Add(new ComboBoxItem { Content = "每日定时", Tag = "daily" });
        triggerCombo.Items.Add(new ComboBoxItem { Content = "间隔轮询", Tag = "interval" });
        triggerCombo.Items.Add(new ComboBoxItem { Content = "文件夹监听", Tag = "watch_folder" });
        triggerCombo.Items.Add(new ComboBoxItem { Content = "Cron 表达式", Tag = "cron" });
        triggerCombo.SelectedIndex = 0;

        var roleCombo = new ComboBox { Padding = new Thickness(8, 5, 8, 5) };
        foreach (var r in _roles.OfType<JsonObject>())
        {
            roleCombo.Items.Add(new ComboBoxItem { Content = r["name"]?.GetValue<string>() ?? "总管", Tag = r["id"]?.GetValue<string>() ?? "lead" });
        }
        if (roleCombo.Items.Count > 0) roleCombo.SelectedIndex = 0;

        var modeCombo = new ComboBox { Padding = new Thickness(8, 5, 8, 5) };
        modeCombo.Items.Add(new ComboBoxItem { Content = "标准执行", Tag = "chat" });
        modeCombo.Items.Add(new ComboBoxItem { Content = "⚡ dsv4.1 并发", Tag = "fanout" });
        modeCombo.SelectedIndex = 0;

        Grid.SetColumn(nameBox, 0);
        Grid.SetColumn(triggerCombo, 2);
        Grid.SetColumn(roleCombo, 4);
        Grid.SetColumn(modeCombo, 6);
        r1.Children.Add(nameBox);
        r1.Children.Add(triggerCombo);
        r1.Children.Add(roleCombo);
        r1.Children.Add(modeCombo);
        fs.Children.Add(r1);

        var paramDock = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
        var paramBox = UiTheme.CreateInput("每日时间 HH:MM（如 08:30）");
        paramBox.Text = "08:30";
        var pickDirBtn = UiTheme.CreatePillButton("选文件夹…", lagoon: true);
        pickDirBtn.Margin = new Thickness(8, 0, 0, 0);
        pickDirBtn.Visibility = Visibility.Collapsed;
        pickDirBtn.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = "选择要持续监听新增文件的文件夹" };
            if (dlg.ShowDialog(this) == true) paramBox.Text = dlg.FolderName;
        };
        triggerCombo.SelectionChanged += (_, _) =>
        {
            string t = (triggerCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "daily";
            pickDirBtn.Visibility = t == "watch_folder" ? Visibility.Visible : Visibility.Collapsed;
            paramBox.Tag = t switch
            {
                "daily" => "每日时间 HH:MM（如 08:30）",
                "interval" => "每隔多少分钟自动执行（如 60）",
                "cron" => "5 段 Cron 表达式（分 时 日 月 周，如 30 8 * * 1-5）",
                "watch_folder" => "点击右侧选择要监听新增文件的本地目录…",
                _ => "每日时间 HH:MM",
            };
            paramBox.Text = t switch
            {
                "daily" => "08:30",
                "interval" => "60",
                "cron" => "30 8 * * 1-5",
                "watch_folder" => "",
                _ => "08:30",
            };
        };
        DockPanel.SetDock(pickDirBtn, Dock.Right);
        paramDock.Children.Add(pickDirBtn);
        paramDock.Children.Add(paramBox);
        fs.Children.Add(paramDock);

        var promptBox = UiTheme.CreateInput("填写触发后交给 Agent 自动执行的指令（可结合 /daily-digest 或 /doc-extract 技能）…", multiline: true);
        promptBox.Height = 56;
        promptBox.Margin = new Thickness(0, 0, 0, 8);
        fs.Children.Add(promptBox);

        var addBtn = UiTheme.CreatePillButton("＋ 创建并启用后台任务", primary: true);
        addBtn.HorizontalAlignment = HorizontalAlignment.Right;
        addBtn.Click += async (_, _) =>
        {
            try
            {
                string t = (triggerCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "daily";
                var payload = new JsonObject
                {
                    ["action"] = "upsert",
                    ["name"] = nameBox.Text.Trim(),
                    ["trigger_type"] = t,
                    ["role_id"] = (roleCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "lead",
                    ["mode"] = (modeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "chat",
                    ["prompt"] = promptBox.Text.Trim(),
                    ["enabled"] = true,
                    ["web_search"] = true,
                };
                if (t == "daily") payload["time_hhmm"] = paramBox.Text.Trim();
                else if (t == "interval") payload["interval_minutes"] = int.TryParse(paramBox.Text.Trim(), out int m) ? m : 60;
                else if (t == "cron") payload["cron_expr"] = paramBox.Text.Trim();
                else if (t == "watch_folder") payload["watch_folder"] = paramBox.Text.Trim();

                await _engine.PostAsync("/api/automations", payload);
                nameBox.Clear();
                promptBox.Clear();
                _statusText.Text = "✓ 已创建后台自动化任务，调度守护线程正在实时值守。";
                _statusText.Foreground = UiTheme.Lagoon;
                _statusText.Visibility = Visibility.Visible;
                await RefreshJobsAsync();
            }
            catch (Exception ex)
            {
                _statusText.Text = ex.Message;
                _statusText.Foreground = UiTheme.DangerText;
                _statusText.Visibility = Visibility.Visible;
            }
        };
        fs.Children.Add(addBtn);
        formCard.Child = fs;
        body.Children.Add(formCard);

        body.Children.Add(new ScrollViewer
        {
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _jobsHost,
        });

        Loaded += async (_, _) =>
        {
            if (roleCombo.Items.Count == 0)
            {
                try
                {
                    var st = await _engine.GetAsync("/api/settings");
                    foreach (var r in (st["roles"]?.AsArray() ?? new JsonArray()).OfType<JsonObject>())
                    {
                        roleCombo.Items.Add(new ComboBoxItem { Content = r["name"]?.GetValue<string>() ?? "总管", Tag = r["id"]?.GetValue<string>() ?? "lead" });
                    }
                    if (roleCombo.Items.Count > 0) roleCombo.SelectedIndex = 0;
                }
                catch { }
            }
            await RefreshJobsAsync();
        };
    }

    private async Task RefreshJobsAsync()
    {
        _jobsHost.Children.Clear();
        var data = await _engine.GetAsync("/api/automations");
        var jobs = data["jobs"]?.AsArray() ?? new JsonArray();
        if (jobs.Count == 0)
        {
            _jobsHost.Children.Add(new TextBlock { Text = "还没有后台自动化任务，可在上方 10 秒创建一个每日简报或目录监听器。", FontSize = 12, Foreground = UiTheme.InkMuted, Margin = new Thickness(4) });
            return;
        }
        foreach (var j in jobs.OfType<JsonObject>())
        {
            string jid = j["id"]?.GetValue<string>() ?? "";
            string jname = j["name"]?.GetValue<string>() ?? "";
            bool en = j["enabled"]?.GetValue<bool>() ?? true;
            string tt = j["trigger_type"]?.GetValue<string>() ?? "daily";
            string trigDesc = tt switch
            {
                "daily" => $"每日 {j["time_hhmm"]?.GetValue<string>()}",
                "interval" => $"每 {j["interval_minutes"]?.GetValue<int>() ?? 60} 分钟",
                "cron" => $"Cron: {j["cron_expr"]?.GetValue<string>()}",
                "watch_folder" => $"监听目录: {Path.GetFileName(j["watch_folder"]?.GetValue<string>() ?? "")}",
                _ => tt,
            };
            string lastSt = j["last_status"]?.GetValue<string>() ?? "idle";
            string lastSum = j["last_summary"]?.GetValue<string>() ?? "";

            var card = new Border
            {
                Background = UiTheme.CardWhite,
                BorderBrush = en ? UiTheme.BrushHex("#4E4296") : UiTheme.LineBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 7),
            };
            var dock = new DockPanel();
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var chk = new CheckBox { Content = "值守", IsChecked = en, Foreground = UiTheme.InkSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            chk.Click += async (_, _) =>
            {
                await _engine.PostAsync("/api/automations", new JsonObject { ["action"] = "toggle", ["id"] = jid, ["enabled"] = chk.IsChecked == true });
                await RefreshJobsAsync();
            };
            var runBtn = UiTheme.CreatePillButton("▶ 立即运行", lagoon: true);
            runBtn.Padding = new Thickness(9, 3, 9, 3);
            runBtn.Margin = new Thickness(0, 0, 6, 0);
            runBtn.Click += async (_, _) =>
            {
                await _engine.PostAsync("/api/automations", new JsonObject { ["action"] = "run_now", ["id"] = jid });
                _statusText.Text = $"✓ 已手动触发任务「{jname}」，正在后台运行。";
                _statusText.Foreground = UiTheme.Lagoon;
                _statusText.Visibility = Visibility.Visible;
                await RefreshJobsAsync();
            };
            var delBtn = UiTheme.CreatePillButton("删除", danger: true);
            delBtn.Padding = new Thickness(8, 3, 8, 3);
            delBtn.Click += async (_, _) =>
            {
                await _engine.PostAsync("/api/automations", new JsonObject { ["action"] = "delete", ["id"] = jid });
                await RefreshJobsAsync();
            };
            string lastRunId = j["last_run_id"]?.GetValue<string>() ?? "";
            acts.Children.Add(chk);
            acts.Children.Add(runBtn);
            if (!string.IsNullOrEmpty(lastRunId))
            {
                var viewBtn = UiTheme.CreatePillButton("📄 结果");
                viewBtn.Padding = new Thickness(8, 3, 8, 3);
                viewBtn.Margin = new Thickness(0, 0, 6, 0);
                string capturedRunId = lastRunId;
                string capturedName = jname;
                viewBtn.Click += async (_, _) =>
                {
                    try
                    {
                        var rData = await _engine.GetAsync($"/api/run?id={Uri.EscapeDataString(capturedRunId)}");
                        string bodyTxt = rData["result"]?.GetValue<string>() ?? rData["error"]?.GetValue<string>() ?? "任务仍在执行或尚无输出。";
                        var popWin = new Window { Owner = this };
                        var (_, pBody) = StarryDialogChrome.WrapWindow(popWin, $"📄 自动化执行结果 · {capturedName}", 680, 560);
                        pBody.Children.Add(new ScrollViewer
                        {
                            MaxHeight = 450,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            Content = UiTheme.CreateMarkdownElement(bodyTxt, UiTheme.InkPrimary, 13),
                        });
                        popWin.ShowDialog();
                    }
                    catch (Exception ex)
                    {
                        _statusText.Text = ex.Message;
                        _statusText.Foreground = UiTheme.DangerText;
                        _statusText.Visibility = Visibility.Visible;
                    }
                };
                acts.Children.Add(viewBtn);
            }
            acts.Children.Add(delBtn);
            DockPanel.SetDock(acts, Dock.Right);
            dock.Children.Add(acts);

            var inf = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(new TextBlock { Text = jname, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, Margin = new Thickness(0, 0, 8, 0) });
            top.Children.Add(UiTheme.CreateBadge(trigDesc, UiTheme.SpruceSoft, UiTheme.Lagoon));
            if (lastSt != "idle")
            {
                var stBg = lastSt is "error" or "failed" ? UiTheme.DangerSoft : UiTheme.CardSoft;
                var stFg = lastSt is "error" or "failed" ? UiTheme.DangerText : UiTheme.BrushHex("#C4B5FD");
                var b = UiTheme.CreateBadge(lastSt, stBg, stFg);
                b.Margin = new Thickness(6, 0, 0, 0);
                top.Children.Add(b);
            }
            inf.Children.Add(top);
            inf.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(lastSum) ? (j["prompt"]?.GetValue<string>() ?? "") : $"最近结果：{lastSum}", FontSize = 11.4, Foreground = UiTheme.InkSecondary, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            dock.Children.Add(inf);
            card.Child = dock;
            _jobsHost.Children.Add(card);
        }
    }
}

// =========================================================================
// 3. 安全与变更中心：文件 Diff 一键回滚 + 分级权限白名单 + 完整操作审计日志
// =========================================================================
public sealed class SafetyAndDiffDialog : Window
{
    private readonly EngineClient _engine;
    private readonly StackPanel _contentHost = new();
    private readonly TextBlock _statusText;
    private readonly Button _tabDiff;
    private readonly Button _tabPerm;
    private readonly Button _tabAudit;
    private string _activeTab;

    public SafetyAndDiffDialog(EngineClient engine, string initialTab = "diff")
    {
        _engine = engine;
        _activeTab = initialTab;
        var (_, body) = StarryDialogChrome.WrapWindow(this, "🛡️ 安全策略、文件 Diff 回滚与操作审计", 860, 690);

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        _tabDiff = UiTheme.CreatePillButton("↩ 文件 Diff 与一键回滚", primary: true);
        _tabPerm = UiTheme.CreatePillButton("🛡️ 分级权限白名单");
        _tabAudit = UiTheme.CreatePillButton("📜 完整操作审计日志");
        _tabDiff.Margin = new Thickness(0, 0, 8, 0);
        _tabPerm.Margin = new Thickness(0, 0, 8, 0);
        _tabDiff.Click += async (_, _) => await SwitchTabAsync("diff");
        _tabPerm.Click += async (_, _) => await SwitchTabAsync("perm");
        _tabAudit.Click += async (_, _) => await SwitchTabAsync("audit");
        tabs.Children.Add(_tabDiff);
        tabs.Children.Add(_tabPerm);
        tabs.Children.Add(_tabAudit);
        body.Children.Add(tabs);

        _statusText = new TextBlock { FontSize = 11.8, Foreground = UiTheme.Lagoon, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
        body.Children.Add(_statusText);

        body.Children.Add(new ScrollViewer
        {
            MaxHeight = 530,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _contentHost,
        });

        Loaded += async (_, _) => await SwitchTabAsync(_activeTab);
    }

    public async Task SwitchTabAsync(string tab, bool keepStatus = false)
    {
        _activeTab = tab;
        void Style(Button b, bool on)
        {
            b.Background = on ? UiTheme.NebulaGradient : UiTheme.CardSoft;
            b.Foreground = on ? Brushes.White : UiTheme.InkSecondary;
            b.BorderBrush = on ? UiTheme.BrushHex("#8F7EFF") : UiTheme.LineBorder;
        }
        Style(_tabDiff, tab == "diff");
        Style(_tabPerm, tab == "perm");
        Style(_tabAudit, tab == "audit");
        if (!keepStatus) _statusText.Visibility = Visibility.Collapsed;
        _contentHost.Children.Clear();
        try
        {
            if (tab == "diff") await RenderDiffTabAsync();
            else if (tab == "perm") await RenderPermTabAsync();
            else await RenderAuditTabAsync();
        }
        catch (Exception ex)
        {
            _statusText.Text = ex.Message;
            _statusText.Foreground = UiTheme.DangerText;
            _statusText.Visibility = Visibility.Visible;
        }
    }

    private async Task RenderDiffTabAsync()
    {
        var data = await _engine.GetAsync("/api/checkpoints");
        var cps = data["checkpoints"]?.AsArray() ?? new JsonArray();
        if (cps.Count == 0)
        {
            _contentHost.Children.Add(new TextBlock
            {
                Text = "暂无文件改动检查点。每当 Agent 修改或新建工作区文件时，系统都会在写入前自动拍下快照并生成高亮 Diff，支持随时一键整轮回滚。",
                FontSize = 12.2,
                Foreground = UiTheme.InkSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 8, 4, 8),
            });
            return;
        }

        foreach (var cp in cps.OfType<JsonObject>())
        {
            string cid = cp["id"]?.GetValue<string>() ?? "";
            bool rolled = cp["rolled_back"]?.GetValue<bool>() ?? false;
            string created = cp["created"]?.GetValue<string>() ?? "";
            var files = cp["files"]?.AsArray() ?? new JsonArray();
            int totAdd = files.OfType<JsonObject>().Sum(f => f["added"]?.GetValue<int>() ?? 0);
            int totDel = files.OfType<JsonObject>().Sum(f => f["removed"]?.GetValue<int>() ?? 0);

            var card = new Border
            {
                Background = UiTheme.CardWhite,
                BorderBrush = rolled ? UiTheme.LineBorder : UiTheme.BrushHex("#4E4296"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10),
            };
            var cs = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (!rolled)
            {
                var undoBtn = UiTheme.CreatePillButton("↩ 一键撤销本轮改动", danger: true);
                undoBtn.Padding = new Thickness(10, 3.5, 10, 3.5);
                undoBtn.Click += async (_, _) =>
                {
                    try
                    {
                        var res = await _engine.PostAsync("/api/checkpoints", new JsonObject { ["action"] = "rollback", ["id"] = cid });
                        _statusText.Text = "✓ " + (res["summary"]?.GetValue<string>() ?? "已回滚文件改动。");
                        _statusText.Foreground = UiTheme.Lagoon;
                        _statusText.Visibility = Visibility.Visible;
                        await SwitchTabAsync("diff", keepStatus: true);
                    }
                    catch (Exception ex)
                    {
                        _statusText.Text = ex.Message;
                        _statusText.Foreground = UiTheme.DangerText;
                        _statusText.Visibility = Visibility.Visible;
                    }
                };
                DockPanel.SetDock(undoBtn, Dock.Right);
                head.Children.Add(undoBtn);
            }
            else
            {
                var doneTag = UiTheme.CreateBadge("已撤销回滚", UiTheme.CardSoft, UiTheme.InkMuted);
                DockPanel.SetDock(doneTag, Dock.Right);
                head.Children.Add(doneTag);
            }

            var leftH = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftH.Children.Add(new TextBlock { Text = $"检查点 {cid} · {files.Count} 个文件", FontSize = 12.8, FontWeight = FontWeights.Bold, Foreground = UiTheme.InkPrimary, Margin = new Thickness(0, 0, 8, 0) });
            leftH.Children.Add(UiTheme.CreateBadge($"+{totAdd} / -{totDel}", UiTheme.SpruceSoft, UiTheme.Lagoon));
            leftH.Children.Add(new TextBlock { Text = created, FontSize = 11, Foreground = UiTheme.InkMuted, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(leftH);
            cs.Children.Add(head);

            foreach (var f in files.OfType<JsonObject>())
            {
                string rel = f["rel_path"]?.GetValue<string>() ?? "";
                string diffTxt = f["diff"]?.GetValue<string>() ?? "";
                cs.Children.Add(new TextBlock { Text = $"📄 {rel}（+{f["added"]?.GetValue<int>() ?? 0} / -{f["removed"]?.GetValue<int>() ?? 0}）", FontFamily = UiTheme.MonoFont, FontSize = 11.4, Foreground = UiTheme.BrushHex("#C4B5FD"), Margin = new Thickness(0, 4, 0, 3) });

                var diffBox = new Border
                {
                    Background = UiTheme.BrushHex("#0A0F24"),
                    BorderBrush = UiTheme.LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 0, 0, 4),
                };
                var tb = new TextBlock { FontFamily = UiTheme.MonoFont, FontSize = 11, TextWrapping = TextWrapping.NoWrap };
                foreach (var ln in diffTxt.Split('\n').Take(48))
                {
                    Brush fg = ln.StartsWith("+") && !ln.StartsWith("+++") ? UiTheme.Lagoon
                        : ln.StartsWith("-") && !ln.StartsWith("---") ? UiTheme.DangerText
                        : ln.StartsWith("@@") ? UiTheme.BrushHex("#A78BFA")
                        : UiTheme.InkSecondary;
                    tb.Inlines.Add(new Run(ln.TrimEnd('\r') + "\n") { Foreground = fg });
                }
                diffBox.Child = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = tb };
                cs.Children.Add(diffBox);
            }
            card.Child = cs;
            _contentHost.Children.Add(card);
        }
    }

    private async Task RenderPermTabAsync()
    {
        var data = await _engine.GetAsync("/api/permissions");
        var pol = data["policy"]?.AsObject() ?? new JsonObject();
        var presets = data["presets"]?.AsArray() ?? new JsonArray();
        string curPreset = pol["preset"]?.GetValue<string>() ?? "strict";

        _contentHost.Children.Add(new TextBlock
        {
            Text = "选择符合你习惯的权限放行级别：只读操作始终自动放行，系统级破坏命令（如递归删盘/改注册表/强制覆盖推送）在任何模式下都会被强制拦截确认。",
            FontSize = 12,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        var presetGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var pr in presets.OfType<JsonObject>())
        {
            string pid = pr["id"]?.GetValue<string>() ?? "";
            string lbl = pr["label"]?.GetValue<string>() ?? pid;
            string desc = pr["description"]?.GetValue<string>() ?? "";
            bool sel = pid == curPreset;
            var card = new Border
            {
                Background = sel ? UiTheme.MakeLinear("#1E2754", "#282266", 35) : UiTheme.CardSoft,
                BorderBrush = sel ? UiTheme.BrushHex("#7C5CFF") : UiTheme.LineBorder,
                BorderThickness = new Thickness(sel ? 1.5 : 1),
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(11),
                Margin = new Thickness(4),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            var ps = new StackPanel();
            ps.Children.Add(new TextBlock { Text = (sel ? "✦ " : "") + lbl, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = sel ? Brushes.White : UiTheme.InkPrimary });
            ps.Children.Add(new TextBlock { Text = desc, FontSize = 11.2, Foreground = UiTheme.InkSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            card.Child = ps;
            card.MouseLeftButtonUp += async (_, _) =>
            {
                await _engine.PostAsync("/api/permissions", new JsonObject { ["action"] = "update", ["preset"] = pid });
                _statusText.Text = $"✓ 已切换到「{lbl}」权限策略。";
                _statusText.Foreground = UiTheme.Lagoon;
                _statusText.Visibility = Visibility.Visible;
                await SwitchTabAsync("perm", keepStatus: true);
            };
            presetGrid.Children.Add(card);
        }
        _contentHost.Children.Add(presetGrid);

        // 细粒度复选开关
        var detailCard = new Border
        {
            Background = UiTheme.CardWhite,
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14),
        };
        var ds = new StackPanel();
        CheckBox MakeFlag(string text, string key) => new()
        {
            Content = text,
            IsChecked = pol[key]?.GetValue<bool>() ?? false,
            Foreground = UiTheme.InkPrimary,
            FontSize = 12.2,
            Margin = new Thickness(0, 0, 0, 8),
        };
        var cWrite = MakeFlag("工作区写文件自动放行（自动留存 Diff 快照可随时一键回滚）", "auto_workspace_write");
        var cShell = MakeFlag("只读与测试白名单命令自动放行（git status / diff / pytest / unittest / dotnet build 等）", "auto_safe_shell");
        var cBrowser = MakeFlag("真实浏览器页面点击与填表自动放行", "auto_browser_interact");
        var cMcp = MakeFlag("已挂载的外部 MCP 工具自动放行", "auto_mcp_tools");
        var cDesktop = MakeFlag("Windows 桌面键鼠模拟操控自动放行（谨慎开启）", "auto_desktop_input");
        ds.Children.Add(cWrite);
        ds.Children.Add(cShell);
        ds.Children.Add(cBrowser);
        ds.Children.Add(cMcp);
        ds.Children.Add(cDesktop);

        ds.Children.Add(new TextBlock { Text = "自定义额外安全命令前缀（每行一条，仅匹配单条无管道命令）：", FontSize = 11.4, Foreground = UiTheme.InkMuted, Margin = new Thickness(0, 4, 0, 4) });
        var customCmds = UiTheme.CreateInput("例如：npm run typecheck", multiline: true);
        customCmds.Height = 54;
        var curCmdArr = pol["custom_safe_commands"]?.AsArray() ?? new JsonArray();
        customCmds.Text = string.Join("\n", curCmdArr.Select(x => x?.GetValue<string>() ?? ""));
        ds.Children.Add(customCmds);

        var saveBtn = UiTheme.CreatePillButton("保存细粒度权限策略", primary: true);
        saveBtn.HorizontalAlignment = HorizontalAlignment.Right;
        saveBtn.Margin = new Thickness(0, 10, 0, 0);
        saveBtn.Click += async (_, _) =>
        {
            await _engine.PostAsync("/api/permissions", new JsonObject
            {
                ["action"] = "update",
                ["auto_workspace_write"] = cWrite.IsChecked == true,
                ["auto_safe_shell"] = cShell.IsChecked == true,
                ["auto_browser_interact"] = cBrowser.IsChecked == true,
                ["auto_mcp_tools"] = cMcp.IsChecked == true,
                ["auto_desktop_input"] = cDesktop.IsChecked == true,
                ["custom_safe_commands"] = customCmds.Text,
            });
            _statusText.Text = "✓ 已保存分级权限白名单，立即生效。";
            _statusText.Foreground = UiTheme.Lagoon;
            _statusText.Visibility = Visibility.Visible;
        };
        ds.Children.Add(saveBtn);
        detailCard.Child = ds;
        _contentHost.Children.Add(detailCard);
    }

    private async Task RenderAuditTabAsync()
    {
        var data = await _engine.GetAsync("/api/permissions");
        var audit = data["audit"]?.AsArray() ?? new JsonArray();

        var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var clearBtn = UiTheme.CreatePillButton("清空审计日志", danger: true);
        clearBtn.Click += async (_, _) =>
        {
            await _engine.PostAsync("/api/permissions", new JsonObject { ["action"] = "clear_audit" });
            await SwitchTabAsync("audit");
        };
        DockPanel.SetDock(clearBtn, Dock.Right);
        topDock.Children.Add(clearBtn);
        topDock.Children.Add(new TextBlock { Text = $"最近 {audit.Count} 条本机/外部工具与审批审计记录（持久化于 audit.jsonl）：", FontSize = 12, Foreground = UiTheme.InkSecondary, VerticalAlignment = VerticalAlignment.Center });
        _contentHost.Children.Add(topDock);

        if (audit.Count == 0)
        {
            _contentHost.Children.Add(new TextBlock { Text = "尚无操作审计记录。", FontSize = 12, Foreground = UiTheme.InkMuted, Margin = new Thickness(4) });
            return;
        }
        foreach (var item in audit.OfType<JsonObject>())
        {
            string dec = item["decision"]?.GetValue<string>() ?? "";
            (string decLbl, Brush bg, Brush fg) = dec switch
            {
                "user_approved" => ("人工批准", UiTheme.LagoonSoft, UiTheme.Lagoon),
                "policy_allowed" => ("策略放行", UiTheme.BrushHex("#25194D"), UiTheme.BrushHex("#E9D5FF")),
                "auto_allowed" => ("自动放行", UiTheme.SpruceSoft, UiTheme.BrushHex("#A5B4FC")),
                "denied" or "cancelled" => ("已拦截", UiTheme.DangerSoft, UiTheme.DangerText),
                _ => (dec, UiTheme.CardSoft, UiTheme.InkSecondary),
            };
            var row = new Border
            {
                Background = UiTheme.CardWhite,
                BorderBrush = UiTheme.LineBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 5),
            };
            var rd = new DockPanel();
            var badge = UiTheme.CreateBadge(decLbl, bg, fg);
            badge.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(badge, Dock.Left);
            rd.Children.Add(badge);

            var tm = new TextBlock { Text = item["time"]?.GetValue<string>() ?? "", FontFamily = UiTheme.MonoFont, FontSize = 10.5, Foreground = UiTheme.InkMuted, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(tm, Dock.Right);
            rd.Children.Add(tm);

            rd.Children.Add(new TextBlock
            {
                Text = $"[{item["role"]?.GetValue<string>()}] {item["action"]?.GetValue<string>()} · {item["target"]?.GetValue<string>()}",
                FontSize = 11.6,
                Foreground = UiTheme.InkPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });
            row.Child = rd;
            _contentHost.Children.Add(row);
        }
    }
}

// =========================================================================
// 4. 真实浏览器操控控制台（本机 Edge / Chrome CDP 持久会话预览）
// =========================================================================
public sealed class BrowserAgentDialog : Window
{
    private readonly EngineClient _engine;
    private readonly TextBlock _metaText;
    private readonly TextBox _urlBox;
    private readonly Image _previewImage;
    private readonly TextBlock _previewEmptyText;
    private readonly Button _openBtn;
    private readonly Button _snapBtn;
    private readonly TextBlock _domPreview;

    public BrowserAgentDialog(EngineClient engine)
    {
        _engine = engine;
        var (_, body) = StarryDialogChrome.WrapWindow(this, "🌐 真实浏览器操控引擎（Edge / Chrome CDP）", 820, 680);

        _metaText = new TextBlock { FontSize = 12, Foreground = UiTheme.Lagoon, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        body.Children.Add(_metaText);

        var navDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        _openBtn = UiTheme.CreatePillButton("打开网页", primary: true);
        _snapBtn = UiTheme.CreatePillButton("刷新快照与截屏", lagoon: true);
        var closeBtn = UiTheme.CreatePillButton("关闭浏览器", danger: true);
        _snapBtn.Margin = new Thickness(6, 0, 6, 0);
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        btns.Children.Add(_openBtn);
        btns.Children.Add(_snapBtn);
        btns.Children.Add(closeBtn);
        DockPanel.SetDock(btns, Dock.Right);
        navDock.Children.Add(btns);

        _urlBox = UiTheme.CreateInput("输入网址（如 https://www.bing.com），Agent 将使用独立持久 Profile 保留你的登录态…");
        _urlBox.Text = "https://www.bing.com";
        _urlBox.Margin = new Thickness(0, 0, 8, 0);
        navDock.Children.Add(_urlBox);
        body.Children.Add(navDock);

        _previewImage = new Image { MaxHeight = 290, Stretch = Stretch.Uniform };
        _previewEmptyText = new TextBlock
        {
            Text = "🌐 浏览器画面预览区\n点击上方「打开网页」启动真实可视化 Edge / Chrome，或直接在聊天中让 Agent 自主浏览与填表",
            FontSize = 12.2,
            Foreground = UiTheme.InkMuted,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            LineHeight = 22,
        };
        var imgGrid = new Grid { MinHeight = 148 };
        imgGrid.Children.Add(_previewEmptyText);
        imgGrid.Children.Add(_previewImage);
        var imgFrame = new Border
        {
            Background = UiTheme.BrushHex("#090E22"),
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 8),
            Child = imgGrid,
        };
        body.Children.Add(imgFrame);

        _domPreview = new TextBlock
        {
            FontFamily = UiTheme.MonoFont,
            FontSize = 11.2,
            Foreground = UiTheme.InkSecondary,
            TextWrapping = TextWrapping.Wrap,
            Text = "点击「打开网页」启动真实可视化 Edge/Chrome；也可直接在聊天中让 Agent 自动调用 browser_open / browser_click / browser_type。",
        };
        body.Children.Add(new Border
        {
            Background = UiTheme.CardSoft,
            BorderBrush = UiTheme.LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(10),
            Child = new ScrollViewer { MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _domPreview },
        });

        _openBtn.Click += async (_, _) => await RunActionAsync("open", new JsonObject { ["url"] = _urlBox.Text.Trim(), ["visible"] = true }, capturePng: true);
        _snapBtn.Click += async (_, _) => await RunActionAsync("snapshot", new JsonObject(), capturePng: true);
        closeBtn.Click += async (_, _) =>
        {
            await _engine.PostAsync("/api/browser", new JsonObject { ["action"] = "close" });
            _previewImage.Source = null;
            _previewEmptyText.Visibility = Visibility.Visible;
            _domPreview.Text = "浏览器实例已关闭（持久登录态已保留在本地 Profile）。";
            await RefreshStatusAsync();
        };

        Loaded += async (_, _) => await RefreshStatusAsync();
    }

    private async Task RefreshStatusAsync()
    {
        try
        {
            var st = await _engine.GetAsync("/api/browser");
            bool avail = st["available"]?.GetValue<bool>() ?? false;
            bool running = st["running"]?.GetValue<bool>() ?? false;
            string name = st["browser_name"]?.GetValue<string>() ?? "未检测到";
            string title = st["title"]?.GetValue<string>() ?? "";
            string url = st["url"]?.GetValue<string>() ?? "";
            _metaText.Foreground = avail ? UiTheme.Lagoon : UiTheme.DangerText;
            _metaText.Text = avail
                ? $"✓ 引擎就绪：{name} ｜ 状态：{(running ? $"运行中 · {title} ({url})" : "待命（按需拉起，支持保留登录态）")}"
                : "未检测到本机 Microsoft Edge 或 Google Chrome，请安装后重启。";
        }
        catch (Exception ex)
        {
            _metaText.Text = "状态查询失败：" + ex.Message;
            _metaText.Foreground = UiTheme.DangerText;
        }
    }

    private async Task RunActionAsync(string action, JsonObject payload, bool capturePng)
    {
        _openBtn.IsEnabled = false;
        _snapBtn.IsEnabled = false;
        try
        {
            _metaText.Text = "正在通过本机 CDP 操控真实浏览器…";
            payload["action"] = action;
            var res = await _engine.PostAsync("/api/browser", payload);
            var snap = res["snapshot"]?.AsObject();
            if (snap != null)
            {
                string title = snap["title"]?.GetValue<string>() ?? "";
                string url = snap["url"]?.GetValue<string>() ?? "";
                var elems = snap["elements"]?.AsArray() ?? new JsonArray();
                _domPreview.Text = $"页面：{title} ({url})\n检测到 {elems.Count} 个可交互 DOM 元素：\n"
                    + string.Join("\n", elems.OfType<JsonObject>().Take(18).Select(e => $"  [{e["index"]}] <{e["tag"]}> {e["text"]}"));
            }
            if (capturePng)
            {
                var shot = await _engine.PostAsync("/api/browser", new JsonObject { ["action"] = "screenshot" });
                string b64 = shot["png_b64"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrEmpty(b64))
                {
                    byte[] raw = Convert.FromBase64String(b64);
                    var bmp = new BitmapImage();
                    using (var ms = new MemoryStream(raw))
                    {
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                    }
                    bmp.Freeze();
                    _previewImage.Source = bmp;
                    _previewEmptyText.Visibility = Visibility.Collapsed;
                }
            }
            await RefreshStatusAsync();
        }
        catch (Exception ex)
        {
            _metaText.Text = "浏览器操控失败：" + ex.Message;
            _metaText.Foreground = UiTheme.DangerText;
        }
        finally
        {
            _openBtn.IsEnabled = true;
            _snapBtn.IsEnabled = true;
        }
    }
}
