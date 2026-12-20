# StarBot（星穹小伴）

**简体中文** | [English](README_EN.md)

> **原生桌面 + 移动端多角色 AI Agent 工作台** · `.NET 8 WPF` 星空客户端（主 UI 原生；语音 RTC 用 WebView2）× 零框架 Python 引擎 × 强模型并发 `deepseek-v4.1-flash` 子代理池 × 完整 6 大 Agent OS 核心引擎

[![License: MITNC-1.0 NAV](https://img.shields.io/badge/License-MITNC--1.0%20NAV-7c3aed.svg)](LICENSE)
[![Windows](https://img.shields.io/badge/Windows-.NET%208%20WPF%20Native-3b82f6.svg)](windows_native/)
[![Backend](https://img.shields.io/badge/Engine-Python%203.11+%20Stdlib-10b981.svg)](app.py)
[![Android](https://img.shields.io/badge/Android-Native%20Java%20Views-f59e0b.svg)](android/)

> 本项目自有代码采用 [MITNC-1.0 NAV 修订版](LICENSE)，允许符合条件的用户免费使用、修改、分发和商用。Anthropic、许可定义的关联方、其直接或间接子公司，以及 Anthropic 和这些子公司的在职员工（含个人身份）均不获授权。
>
> 不得代被排除方使用、向其转授，或将代码集成到 Anthropic 及其子公司的产品或服务中。独立用户可为自身目的使用 Claude、Claude Code 或 API。再分发须保留版权声明及完整许可，衍生作品须遵守第 2 条。既有授权及单独许可的材料不受影响。

**StarBot（星穹小伴）** 是一款源码公开、本地优先（Local-First）的多模型 AI Agent 操作系统级工作台。<br>
它摒弃臃肿的 Electron 壳，采用 **`.NET 8 WPF` 自绘星空粒子桌面端** 与 **Android 原生 View 客户端**（**主 UI 均为原生实现**；实时语音 RTC 分别使用嵌入式 **WebView2 / WebView**），并在后端以极简 Python 标准库完整实现了 **高并发子代理池、外部 Stdio MCP 挂载、Skills SOP 技能系统、本地 SQLite FTS5 知识库 RAG、真实浏览器 CDP 操控、文件写前快照 Diff 与一键回滚、分级权限白名单审计、后台定时/文件夹值守自动化、以及电脑关机云端离线接力**。

---

## 核心特性一览

### 1. 强模型大脑 × 高并发 `deepseek-v4.1-flash` 子代理池
- **主副协同降本提速**：让推理强模型（如 `gemini-4-neon`、`Claude`、`GPT`、`Codex` 等）专注顶层规划与综合汇总，固定将高并发调研、批量读文件、多源交叉验证拆派给 **`deepseek-v4.1-flash`** 子代理池（支持 `2 / 4 / 6 / 8 / 10 路` 并行上限可调）。
- **三条调度通道全打通**：
  1. **Antigravity ACP 原生 stdio MCP 自动挂载**：桌面引擎通过 `--mcp-subagent` 自动向 ACP 注册 `spawn_subagents` 工具。
  2. **OpenAI 兼容 API 原生 Function Calling**：所有支持 Tool Call 的 API 角色自动获得 `spawn_subagents` 并发工具。
  3. **通用显式高并发拆单模式（`⚡ 高并发子代理`）**：无需底层模型支持 Tool Calling，也可由主模型自动拆单 → 并行执行 → 自动汇总。

### 2. 完整 6 大 Agent OS 核心引擎
| 能力支柱 | 核心模块 | 关键亮点 |
| --- | --- | --- |
| **外部 MCP 生态中心** | [`agent_extensions.py`](agent_extensions.py) | 图形化挂载任意外部 Stdio MCP Server（GitHub / Filesystem / SQLite / Fetch / 自定义脚本），支持实时 `tools/list` 探测与跨通道同步。 |
| **Skills 标准化技能 SOP** | [`agent_extensions.py`](agent_extensions.py) | 内置 5 套高频工程 SOP（`/code-review`、`/bug-hunt`、`/research-brief`、`/doc-extract`、`/daily-digest`），支持中文 `/技能名` 快捷调用、常驻注入与工作区 `.agent/skills/*/SKILL.md` 自动发现。 |
| **零依赖本地知识库 (RAG)** | [`agent_extensions.py`](agent_extensions.py) | 基于内置 **SQLite FTS5 + 中英文混合分词 + BM25 检索**，无需外部向量数据库即可导入本地代码库与文档目录，支持 `@引用` 与 Agent 自动检索。 |
| **真实浏览器操控 (CDP)** | [`browser_agent.py`](browser_agent.py) | 零第三方依赖的纯原生 **RFC 6455 WebSocket + Edge/Chrome CDP** 引擎；支持可视化/无头切换、DOM 元素编号快照交互（点击/填表/滚动/JS 求值）、持久化登录态与手动关窗自愈。 |
| **写前快照 Diff 与分级安全** | [`checkpoints.py`](checkpoints.py) / [`permissions.py`](permissions.py) | `严格审批 / 平衡模式 / 工作区自治` 三档权限策略；安全只读/测试命令白名单；破坏性高危命令硬拦截；每次文件改写自动留存快照、生成 Unified Diff 并支持**一键撤销整轮改动**；全链路写入 `audit.jsonl`。 |
| **后台自动化与目录值守** | [`automations.py`](automations.py) | 支持**每日定时 / 固定间隔 / 5 段 Cron 表达式 / 本机文件夹新增变更监听**；内置任务槽位忙自动重试与桌面完成弹窗提醒。 |

### 3. 原生多端体验与离线接力
- **Windows 三态桌面形态（主 UI 原生）**：主工作台窗口、置顶悬浮迷你小窗、透明像素胶囊桌面小伴三态无缝切换；实时语音通话通过嵌入式 WebView2 完成 RTC，切换形态时不丢草稿、不断任务、不断语音会话。
- **多角色小队协作 & 上下文管理**：内置 8 位可自定义专家角色，支持私聊、群聊、总管路由派单、多角色 Swarm 协同、`@ 引用` 上下文注入、`🗜 压缩` 长对话摘要压缩、以及任务运行期**排队续发**。
- **Android 原生客户端 + 云端离线接力**：
  - 电脑在线时，手机/平板经局域网固定证书 TLS 直连本机工作台，远程委派电脑执行本机任务。
  - 电脑关机或离网时，自动无缝切换至自托管接力服务（[`relay_server.py`](relay_server.py)）继续对话；涉及本机文件的任务自动挂起为「等待电脑上线」，电脑重连后按原角色单次精准执行。

---

## 系统架构

```mermaid
flowchart TD
    subgraph Clients["原生客户端层"]
        Win[".NET 8 WPF 桌面端<br/>主 UI 原生 · 语音 RTC=WebView2"]
        And["Android 原生 View 客户端<br/>语音 RTC=WebView · LAN TLS + 离线接力"]
        Side["Antigravity Sidecar 插件<br/>IDE 侧栏嵌入"]
    end

    subgraph Core["本地 Agent OS 引擎（Python 3.11+ 标准库）"]
        API["app.py / native_engine.py<br/>回环 HTTP + 会话令牌鉴权"]
        Orch["engine.py / agent_loop.py<br/>多角色路由 · Swarm · 上下文压缩"]
        Pool["subagent_pool.py<br/>强模型 × dsv4.1 2~10 路并发池"]
        Ext["agent_extensions.py<br/>外部 Stdio MCP · Skills SOP · FTS5 RAG"]
        Safe["permissions.py / checkpoints.py<br/>三档权限 · 高危拦截 · Diff 快照回滚 · 审计"]
        Auto["browser_agent.py / automations.py<br/>Edge/Chrome CDP · Cron/文件夹值守"]
    end

    subgraph Models["多大脑后端 & 离线接力"]
        ACP["Antigravity ACP / Codex"]
        Cloud["OpenCode Go / xAI Grok / OpenAI 兼容 API"]
        Local["Ollama / LM Studio / llama.cpp"]
        Relay["relay_server.py（可选自托管）<br/>电脑关机云端离线续聊"]
    end

    Win --> API
    And -->|在线局域网 TLS| API
    And -->|电脑离线自动切换| Relay
    Side --> API
    API --> Orch
    Orch --> Pool
    Orch --> Ext
    Orch --> Safe
    Orch --> Auto
    Orch --> ACP
    Orch --> Cloud
    Orch --> Local
    Pool --> Cloud
    API <-->|增量同步与离线任务回补| Relay
```

---

## 界面实拍预览

> 以下全部截图均在空白隔离测试目录中采集，不包含任何个人数据、真实路径或凭据信息。

| Agent 主工作台（三栏原生星空界面） | 强模型 × `deepseek-v4.1-flash` 高并发子代理池 |
| :---: | :---: |
| ![Agent 主工作台](docs/screenshots/01-agent-workspace.png) | ![高并发子代理池](docs/screenshots/02-dsv41-subagent-pool.png) |

| 外部 Stdio MCP 服务挂载中心 | Skills 标准化技能 SOP 库 |
| :---: | :---: |
| ![MCP 扩展中心](docs/screenshots/03-mcp-extensions.png) | ![Skills 技能 SOP](docs/screenshots/04-skills-sop.png) |

| 文件写前快照 Unified Diff 与一键回滚 | 三档分级权限策略与命令白名单 |
| :---: | :---: |
| ![Diff 与一键回滚](docs/screenshots/05-diff-rollback.png) | ![权限策略与白名单](docs/screenshots/06-permissions-policy.png) |

| 后台自动化调度与目录值守 | 真实浏览器操控引擎（Edge / Chrome CDP） |
| :---: | :---: |
| ![自动化值守中心](docs/screenshots/07-automations.png) | ![浏览器 CDP 引擎](docs/screenshots/08-browser-cdp.png) |

---

## 快速开始

### 环境要求
- **Python 3.11+**（运行核心引擎与全套单元测试零强制第三方依赖）
- **Windows 10 / 11 + .NET 8.0 SDK**（编译 WPF 桌面端时必需；语音功能需要本机 WebView2 Runtime）
- 可选：`PyInstaller` + `cryptography`（打包单文件桌面 EXE 与局域网 TLS 证书）
- 可选：JDK 17 + Android SDK Build-Tools（编译 Android 原生 APK）

### 方式一：源码直接启动（最快体验）

```powershell
# 1. 克隆仓库
git clone https://github.com/nanf4679-NAV/starbot.git starbot
cd starbot

# 2. 使用独立数据目录启动本地引擎并在浏览器预览
python -B app.py --open --data-dir "$env:TEMP\starbot-data"

# 或直接双击根目录 START.cmd
```

### 方式二：编译 Windows 原生单文件桌面端（推荐）

```powershell
# 准备打包依赖（仅编译 EXE 时需要）
python -m pip install pyinstaller cryptography

# 一键编译嵌入 Python 引擎的 .NET 8 WPF 单文件应用
.\build-desktop.ps1

# 产物位置：.\dist\StarBot.exe（同步提供中文名副本 .\dist\星穹小伴.exe）
.\dist\StarBot.exe
```

### 方式三：运行全量自动化测试（90 项单测）

```powershell
python -B -m unittest discover -s tests -v
```

### 方式四：可选部署云端离线接力服务 & 编译 Android 原生端

```powershell
# 1. 启动云端离线接力服务
# 默认 --host 0.0.0.0（云主机/局域网可连）；务必加 HTTPS 反代或防火墙。
# Sync/Tablet 令牌写入 ./relay-data/relay_auth.json，不会打印到日志。
# 仅本机调试可改：--host 127.0.0.1
python -B relay_server.py --port 8787 --data-dir ./relay-data

# 2. 编译 Android APK（主 UI 原生；语音 RTC 用 WebView。需 Android SDK 与签名环境变量）
python -B .\android\build.py `
  --build-tools "$env:AGY_BUILD_TOOLS" `
  --android-jar "$env:AGY_ANDROID_JAR" `
  --keystore "$env:AGY_KEYSTORE" `
  --alias starbot `
  --output .\dist\StarBot-Android.apk
```

---

## 首次使用配置与隐私安全保证

1. **零内置账号与零硬编码密钥**：本源码仓库不包含任何个人 API Key、OAuth 登录态、服务器地址或历史对话。首次运行后，请在界面右上角「**成员与模型配置**」或「**更多 → 设置**」中按需填入您自己的模型 API Key（或连接本机已登录的 Antigravity ACP / Codex / Ollama）。
2. **本地加密隔离存储**：Windows 上所有敏感 API Key 与语音密钥均通过系统级 **Windows DPAPI**（绑定当前登录用户）加密存储于 `%LOCALAPPDATA%\StarBot\credentials\`，绝不写入源码目录或日志。
3. **更多安全细节**：请参阅 [SECURITY.md](SECURITY.md) 与 [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。

---

## 项目目录结构

```text
.
├── app.py                   # 回环 HTTP API 网关与 Web 静态服务
├── native_engine.py         # 供 .NET 8 WPF 嵌入的无头原生引擎入口（含 --mcp-subagent）
├── engine.py                # 核心任务编排器、会话存储、多角色派单与 Swarm 调度
├── agent_loop.py            # 通用 Agent 工具调用循环（支持 Function Calling 与高并发子代理）
├── subagent_pool.py         # 强模型 × deepseek-v4.1-flash 高并发子代理执行池与 MCP 桥接
├── agent_extensions.py      # 外部 Stdio MCP 管理、Skills SOP 技能库、SQLite FTS5 本地知识库
├── browser_agent.py         # 零依赖 RFC 6455 WebSocket + Edge/Chrome CDP 浏览器引擎
├── permissions.py           # 三档权限策略、安全命令白名单、高危硬拦截与 audit.jsonl 审计
├── checkpoints.py           # 文件写前快照、Unified Diff 生成与一键撤销回滚
├── automations.py           # 定时 / 间隔 / 5 段 Cron / 文件夹监听后台值守调度器
├── providers.py             # Antigravity ACP / 本地模型 (Ollama/LM Studio/llama.cpp) 适配
├── connectors.py            # Codex / OpenCode Go / xAI Grok / OpenAI 兼容 API 连接器
├── computer_use.py          # Windows 本机文件、命令、桌面键鼠操控与安全边界
├── voice.py                 # 实时语音 SDP 交换与语音派单桥接
├── tablet.py                # Android 局域网固定证书 TLS 代理与设备配对
├── relay_server.py          # 可选自托管云端离线接力服务
├── relay_sync.py            # 电脑端离线接力增量同步与断线续传任务回补
├── roles.json               # 默认 8 位专家角色模板（无密钥、无端点）
├── windows_native/          # .NET 8 WPF Windows 客户端源码（C#；主 UI 原生，语音 WebView2）
├── android/                 # Android 客户端源码（Java；主 UI 原生 View，语音 WebView）与零 Gradle 构建脚本
├── sidecars/                # Antigravity IDE 侧栏 Sidecar 插件
├── web/                     # 轻量浏览器预览端静态资源
├── tests/                   # 90 项端到端与模块单元测试套件
├── tools/pack_source.py     # 自动脱敏源码打包工具
├── docs/                    # 架构手册与脱敏界面截图
├── SECURITY.md              # 安全模型与隐私说明
├── CONTRIBUTING.md          # 贡献与开发指南
└── LICENSE                  # 项目自定义许可证
```

---

## 许可与独立声明

- 本版本采用[MITNC-1.0 NAV 修订版](LICENSE)，请在许可范围内使用、二次开发和贡献（请参阅 [CONTRIBUTING.md](CONTRIBUTING.md)）。
- **独立项目声明**：本项目为独立的源码公开客户端与编排工具，与 Google、Antigravity、OpenAI、DeepSeek、xAI、阿里云百炼或任何第三方模型厂商均无官方隶属或背书关系。各第三方服务与 CLI 工具的使用均受其各自服务条款约束。
