"""固定高速子代理并发池（默认 opencode / deepseek-v4.1-flash）与本地 MCP 桥接协议。"""

from concurrent.futures import ThreadPoolExecutor, as_completed
from dataclasses import replace
import http.client
import json
import os
from pathlib import Path
import sys
import threading
import time
from urllib.parse import urlsplit
from uuid import uuid4

from machine import atomic_write
from providers import ProviderError


DEFAULT_SUBAGENT_CONFIG = {
    'enabled': True,
    'provider': 'opencode',
    'model': 'deepseek-v4.1-flash',
    'thinking': 'low',
    'endpoint': '',
    'max_concurrency': 6,
}

FOCUS_PROMPTS = {
    'research': (
        '你是高并发调研子代理。专注核查资料、搜集事实与来源，明确区分已证实信息与待确认项。'
        '不要写客套寒暄，直接输出高信息密度的结构化要点与证据（简体中文）。'
    ),
    'code': (
        '你是高并发代码分析子代理。先用只读工具核实真实文件路径、符号与行号再下结论，'
        '绝不凭空猜测未读过的源码。直接返回精准定位、根因分析与可行改动建议（简体中文）。'
    ),
    'analyze': (
        '你是高并发对比与分析子代理。结论先行，用简洁要点、关键指标或对比表直击核心利弊与风险，'
        '不要铺垫废话（简体中文）。'
    ),
    'write': (
        '你是高并发内容起草子代理。严格按照子任务指定的目标、格式与语气交付可直接复用的高质量文本，'
        '不要附加多余说明（简体中文）。'
    ),
    'general': (
        '你是高并发执行子代理。聚焦分派给你的单一子任务，有工具可用时优先核查真实信息，'
        '直接交付准确、紧凑、可被主模型直接汇总的结构化结果（简体中文）。'
    ),
}


class SubagentConfigStore:
    """持久化读写子代理池配置（<data_dir>/subagent-config.json）。"""

    def __init__(self, data_dir):
        self.path = Path(data_dir) / 'subagent-config.json'
        self.lock = threading.Lock()

    def read(self):
        cfg = dict(DEFAULT_SUBAGENT_CONFIG)
        if not self.path.is_file():
            return cfg
        try:
            raw = json.loads(self.path.read_text(encoding='utf-8'))
            if isinstance(raw, dict):
                if isinstance(raw.get('enabled'), bool):
                    cfg['enabled'] = raw['enabled']
                if isinstance(raw.get('provider'), str) and raw['provider'] in ('opencode', 'openai', 'grok', 'ollama', 'lmstudio', 'llamacpp'):
                    cfg['provider'] = raw['provider']
                if isinstance(raw.get('model'), str) and raw['model'].strip():
                    cfg['model'] = raw['model'].strip()[:120]
                if raw.get('thinking') in (None, '', 'low', 'medium', 'high'):
                    cfg['thinking'] = raw['thinking'] or None
                if isinstance(raw.get('endpoint'), str):
                    cfg['endpoint'] = raw['endpoint'].strip()[:300]
                if isinstance(raw.get('max_concurrency'), int):
                    cfg['max_concurrency'] = max(1, min(12, raw['max_concurrency']))
        except (OSError, ValueError):
            pass
        return cfg

    def update(self, patch):
        if not isinstance(patch, dict):
            raise ValueError('子代理配置格式无效。')
        with self.lock:
            cfg = self.read()
            if 'enabled' in patch:
                cfg['enabled'] = bool(patch['enabled'])
            if 'provider' in patch:
                prov = str(patch['provider'] or '').strip()
                if prov not in ('opencode', 'openai', 'grok', 'ollama', 'lmstudio', 'llamacpp'):
                    raise ValueError('子代理仅支持高速 API 或本地模型后端。')
                cfg['provider'] = prov
            if 'model' in patch:
                mdl = str(patch['model'] or '').strip()
                if not mdl or len(mdl) > 120:
                    raise ValueError('请填写有效的子代理模型名称。')
                cfg['model'] = mdl
            if 'thinking' in patch:
                th = patch['thinking']
                if th not in (None, '', 'low', 'medium', 'high'):
                    raise ValueError('子代理思考强度仅支持留空或 low / medium / high。')
                cfg['thinking'] = th or None
            if 'endpoint' in patch:
                cfg['endpoint'] = str(patch['endpoint'] or '').strip()[:300]
            if 'max_concurrency' in patch:
                try:
                    n = int(patch['max_concurrency'])
                except (TypeError, ValueError) as exc:
                    raise ValueError('并发数需为 1–12 的整数。') from exc
                cfg['max_concurrency'] = max(1, min(12, n))
            self.path.parent.mkdir(parents=True, exist_ok=True)
            atomic_write(self.path, json.dumps(cfg, ensure_ascii=False, indent=2) + '\n', True)
            return cfg


def normalize_subagent_tasks(raw_tasks, max_tasks=10):
    """标准化并校验主模型提交的并发子任务清单。"""
    if not isinstance(raw_tasks, list) or not raw_tasks:
        raise ValueError('请提供至少 1 项子代理任务（tasks 非空数组）。')
    cleaned = []
    for idx, item in enumerate(raw_tasks[:max_tasks], 1):
        if isinstance(item, str):
            inst = item.strip()
            title = f'子任务 {idx}'
            focus = 'general'
        elif isinstance(item, dict):
            inst = str(item.get('instruction') or item.get('prompt') or item.get('task') or '').strip()
            title = str(item.get('title') or item.get('name') or f'子任务 {idx}').strip()[:80]
            focus = str(item.get('focus') or 'general').strip().lower()
            if focus not in FOCUS_PROMPTS:
                focus = 'general'
        else:
            continue
        if not inst:
            continue
        cleaned.append({
            'index': len(cleaned) + 1,
            'title': title or f'子任务 {len(cleaned) + 1}',
            'instruction': inst[:4500],
            'focus': focus,
        })
    if not cleaned:
        raise ValueError('子代理任务内容不能为空。')
    return cleaned


def run_parallel_subagents(
    tasks,
    *,
    config,
    call_step,
    parent_session_id='subagent',
    workspace=None,
    toolbox=None,
    artifacts=None,
    run_id='',
    parent_role_id='lead',
    log=None,
    local=False,
    allow_cloud_tools=False,
    max_concurrency=None,
    cancel_check=None,
):
    """使用固定高速模型（默认 opencode / deepseek-v4.1-flash）真并发执行多路只读+联网子代理。"""
    from agent_loop import run_agent_toolbelt
    from engine import Role

    cleaned = normalize_subagent_tasks(tasks, max_tasks=10)
    provider = config.get('provider') or 'opencode'
    model = config.get('model') or 'deepseek-v4.1-flash'
    thinking = config.get('thinking')
    endpoint = config.get('endpoint') or None
    cap = int(max_concurrency or config.get('max_concurrency') or 6)
    workers = max(1, min(cap, len(cleaned), 12))

    if local and provider in ('opencode', 'openai', 'grok'):
        raise ProviderError('当前处于「仅本地模式」，无法调用云端高速子代理（关闭仅本地后即可高并发执行）。')

    if log:
        titles = '、'.join(t['title'][:22] for t in cleaned[:4])
        more = f' 等 {len(cleaned)} 项' if len(cleaned) > 4 else ''
        log(
            parent_role_id,
            'subagent_batch',
            f'⚡ 启动 {workers} 路并发 {model} 子代理（共 {len(cleaned)} 项任务）：{titles}{more}',
        )

    batch_started = time.monotonic()
    completed_count = 0
    count_lock = threading.Lock()

    def _run_one(task):
        nonlocal completed_count
        if cancel_check and cancel_check():
            return {
                'index': task['index'],
                'title': task['title'],
                'ok': False,
                'duration_s': 0.0,
                'output': '',
                'error': '已按用户指令停止。',
            }
        t0 = time.monotonic()
        sub_sid = f'{parent_session_id}:dsv41:{task["index"]}:{uuid4().hex[:6]}'
        sub_role = Role(
            id=f'sub_{task["index"]}',
            name=f'{model} 子代理 #{task["index"]}',
            description=task['title'],
            system=FOCUS_PROMPTS.get(task['focus'], FOCUS_PROMPTS['general']),
            provider=provider,
            model=model,
            thinking=thinking,
            endpoint=endpoint,
            session_id=sub_sid,
            cancel_check=cancel_check,
        )
        sub_messages = [
            {'role': 'system', 'content': sub_role.system},
            {'role': 'user', 'content': f'【子任务：{task["title"]}】\n{task["instruction"]}'},
        ]
        try:
            # 子代理默认只读工作区 + 联网 + 计算（关闭写文件与桌面键鼠，保证多路真并发绝对安全不冲突），且禁止递归派子代理
            turn = run_agent_toolbelt(
                sub_role,
                'subagent',
                sub_messages,
                call_step,
                workspace=workspace if allow_cloud_tools else None,
                toolbox=toolbox,
                artifacts=artifacts,
                run_id=run_id,
                log=None,  # 避免 6 路并发细碎内部步骤刷屏主时间线，汇总成清晰的批次/单任务完成条
                local=local,
                allow_cloud_tools=allow_cloud_tools,
                allow_workspace_edits=False,
                computer_use=False,
                allow_subagents=False,
            )
            dt = round(time.monotonic() - t0, 2)
            text = (turn.reply or '').strip()[:6000]
            with count_lock:
                completed_count += 1
                done_n = completed_count
            if log:
                snippet = text.replace('\r', ' ').replace('\n', ' ')[:90]
                log(
                    parent_role_id,
                    'subagent_done',
                    f'[{done_n}/{len(cleaned)}] {model} 完成「{task["title"]}」（{dt:.1f}s）：{snippet}',
                )
            return {
                'index': task['index'],
                'title': task['title'],
                'ok': True,
                'duration_s': dt,
                'output': text,
                'error': '',
            }
        except Exception as exc:
            dt = round(time.monotonic() - t0, 2)
            err_msg = str(exc)[:220]
            with count_lock:
                completed_count += 1
                done_n = completed_count
            if log:
                log(
                    parent_role_id,
                    'subagent_error',
                    f'[{done_n}/{len(cleaned)}] {model} 子任务「{task["title"]}」失败（{dt:.1f}s）：{err_msg}',
                )
            return {
                'index': task['index'],
                'title': task['title'],
                'ok': False,
                'duration_s': dt,
                'output': '',
                'error': err_msg,
            }

    results = []
    with ThreadPoolExecutor(max_workers=workers) as pool:
        futs = [pool.submit(_run_one, task) for task in cleaned]
        for fut in as_completed(futs):
            results.append(fut.result())

    results.sort(key=lambda item: item['index'])
    wall_s = round(time.monotonic() - batch_started, 2)
    ok_n = sum(1 for r in results if r['ok'])
    return {
        'model': model,
        'provider': provider,
        'concurrency': workers,
        'total': len(results),
        'succeeded': ok_n,
        'failed': len(results) - ok_n,
        'wall_seconds': wall_s,
        'results': results,
    }


def format_subagent_report(batch_result):
    """将并发子代理集群的汇总结果格式化为供主模型快速吸收的紧凑 Markdown。"""
    header = (
        f'【高并发子代理汇总｜模型：{batch_result["model"]}｜并发：{batch_result["concurrency"]} 路｜'
        f'成功：{batch_result["succeeded"]}/{batch_result["total"]}｜总耗时：{batch_result["wall_seconds"]:.1f}s】'
    )
    sections = [header]
    for item in batch_result.get('results') or ():
        if item.get('ok'):
            sections.append(
                f'### [{item["index"]}] {item["title"]}（{item["duration_s"]:.1f}s）\n{item["output"]}'
            )
        else:
            sections.append(
                f'### [{item["index"]}] {item["title"]}（失败 · {item["duration_s"]:.1f}s）\n错误：{item["error"]}'
            )
    return '\n\n'.join(sections)[:28000]


def run_mcp_stdio_server(stdin=None, stdout=None):
    """
    面向 Antigravity ACP 等原生客户端的本地 stdio MCP Server。
    不接触任何明文 API Key，仅通过本机回环令牌桥接回调 agy-engine 的 /api/subagents/run。
    """
    if stdin is None and sys.stdin is not None and hasattr(sys.stdin, 'reconfigure'):
        try:
            sys.stdin.reconfigure(encoding='utf-8', errors='replace')
        except (OSError, ValueError):
            pass
    if stdout is None and sys.stdout is not None and hasattr(sys.stdout, 'reconfigure'):
        try:
            sys.stdout.reconfigure(encoding='utf-8', errors='replace')
        except (OSError, ValueError):
            pass
    in_stream = stdin if stdin is not None else sys.stdin
    out_stream = stdout if stdout is not None else sys.stdout
    if in_stream is None or out_stream is None:
        return
    engine_url = os.environ.get('STARRY_SUBAGENT_BRIDGE_URL', '').strip()
    token = os.environ.get('STARRY_SUBAGENT_BRIDGE_TOKEN', '').strip()
    session_id = os.environ.get('STARRY_SUBAGENT_SESSION_ID', '').strip()
    model_label = os.environ.get('STARRY_SUBAGENT_MODEL', 'deepseek-v4.1-flash').strip() or 'deepseek-v4.1-flash'
    max_conc = int(os.environ.get('STARRY_SUBAGENT_MAX_CONC', '6') or '6')

    tool_schema = {
        'name': 'spawn_dsv41_subagents',
        'description': (
            f'高并发派发 1~10 个固定 {model_label} 子代理并行执行子任务（最高 {max_conc} 路真并发）。'
            '每个子代理内置联网搜索、网页抓取、计算器与工作区只读检索工具，互不干扰。'
            '适合多文件并行代码分析、多维度资料调研、多方案对比与批量草稿生成；汇总结果后由你进行最终判断与整合。'
        ),
        'inputSchema': {
            'type': 'object',
            'properties': {
                'tasks': {
                    'type': 'array',
                    'minItems': 1,
                    'maxItems': 10,
                    'description': '需要并发执行的独立子任务列表（每项互相独立、说明清晰）。',
                    'items': {
                        'type': 'object',
                        'properties': {
                            'title': {'type': 'string', 'description': '简短任务标题（如：分析 engine.py 并发锁）'},
                            'instruction': {'type': 'string', 'description': '完整自包含的执行要求（含目标路径/问题/输出格式）'},
                            'focus': {
                                'type': 'string',
                                'enum': ['research', 'code', 'analyze', 'write', 'general'],
                                'description': '子代理专长侧重方向',
                            },
                        },
                        'required': ['title', 'instruction'],
                    },
                },
                'max_concurrency': {
                    'type': 'integer',
                    'minimum': 1,
                    'maximum': 12,
                    'description': f'可选并发数（默认 {max_conc}）',
                },
            },
            'required': ['tasks'],
        },
    }

    def _emit(obj):
        out_stream.write(json.dumps(obj, ensure_ascii=True) + '\n')
        out_stream.flush()

    def _call_bridge(arguments):
        if not engine_url or not token:
            raise ValueError('本地子代理桥接地址未配置。')
        addr = urlsplit(engine_url)
        if addr.hostname not in ('127.0.0.1', 'localhost'):
            raise ValueError('仅允许连接本机回环引擎。')
        body = {
            'session_id': session_id,
            'tasks': arguments.get('tasks') if isinstance(arguments, dict) else [],
            'max_concurrency': arguments.get('max_concurrency') if isinstance(arguments, dict) else None,
        }
        conn = http.client.HTTPConnection(addr.hostname, addr.port or 80, timeout=300)
        try:
            conn.request(
                'POST',
                addr.path or '/api/subagents/run',
                json.dumps(body, ensure_ascii=False).encode('utf-8'),
                {'Content-Type': 'application/json', 'X-Workbench-Token': token},
            )
            resp = conn.getresponse()
            raw = resp.read(2_000_000).decode('utf-8', errors='replace')
            data = json.loads(raw)
            if resp.status != 200:
                raise ValueError(data.get('error') or f'HTTP {resp.status}')
            return data.get('report') or format_subagent_report(data)
        finally:
            conn.close()

    for line in in_stream:
        line = line.strip()
        if not line:
            continue
        try:
            req = json.loads(line)
        except ValueError:
            continue
        if not isinstance(req, dict):
            continue
        req_id = req.get('id')
        method = req.get('method', '')
        if req_id is None:
            continue
        if method == 'initialize':
            _emit({
                'jsonrpc': '2.0',
                'id': req_id,
                'result': {
                    'protocolVersion': '2024-11-05',
                    'capabilities': {'tools': {}},
                    'serverInfo': {'name': 'starry-dsv41-subagents', 'version': '1.0.0'},
                },
            })
        elif method == 'ping':
            _emit({'jsonrpc': '2.0', 'id': req_id, 'result': {}})
        elif method == 'tools/list':
            _emit({'jsonrpc': '2.0', 'id': req_id, 'result': {'tools': [tool_schema]}})
        elif method == 'tools/call':
            params = req.get('params') or {}
            name = params.get('name')
            args = params.get('arguments') or {}
            if name != 'spawn_dsv41_subagents':
                _emit({
                    'jsonrpc': '2.0',
                    'id': req_id,
                    'error': {'code': -32601, 'message': f'Unknown tool: {name}'},
                })
                continue
            try:
                report = _call_bridge(args)
                _emit({
                    'jsonrpc': '2.0',
                    'id': req_id,
                    'result': {
                        'content': [{'type': 'text', 'text': report}],
                        'isError': False,
                    },
                })
            except Exception as exc:
                _emit({
                    'jsonrpc': '2.0',
                    'id': req_id,
                    'result': {
                        'content': [{'type': 'text', 'text': f'子代理并发调用失败：{exc}'}],
                        'isError': True,
                    },
                })
        else:
            _emit({
                'jsonrpc': '2.0',
                'id': req_id,
                'error': {'code': -32601, 'message': f'Method not supported: {method}'},
            })


if __name__ == '__main__':
    run_mcp_stdio_server()
