"""Text model adapters. Local HTTP requests only connect to numeric loopback."""

import atexit
import http.client
import json
import os
from pathlib import Path
import queue
import shutil
import subprocess
import tempfile
import threading
import time
from urllib.parse import urlsplit

import metering
import verification
from artifact_types import IMAGE_TYPES, PREVIEW_LIMIT, TEXT_SUFFIXES


class ProviderError(RuntimeError):
    pass


class VerificationRequired(ProviderError):
    cli_pid = None

    def __init__(self):
        super().__init__(verification.NOTICE)


def local_endpoint(url):
    if not isinstance(url, str):
        raise ProviderError('请配置本地模型服务的 HTTP 地址。')
    try:
        address = urlsplit(url)
        port = address.port or 80
    except ValueError as exc:
        raise ProviderError('本地模型服务地址无效。') from exc
    if (address.scheme != 'http' or address.hostname not in ('localhost', '127.0.0.1', '::1')
            or address.username is not None or address.path not in ('', '/')
            or address.query or address.fragment or address.port == 0):
        raise ProviderError('本地模型地址只接受无路径的 HTTP 回环地址。')
    host = '[::1]' if address.hostname == '::1' else '127.0.0.1'
    return f'http://{host}:{port}'


def _format_local_messages(messages, *, ollama=False):
    formatted = []
    has_images = False
    for m in messages:
        imgs = m.get('_images') or ()
        if imgs:
            has_images = True
            if ollama:
                formatted.append({'role': m['role'], 'content': m['content'], 'images': [img['b64'] for img in imgs]})
            else:
                parts = [{'type': 'text', 'text': m['content']}]
                for img in imgs:
                    parts.append({'type': 'image_url', 'image_url': {'url': f'data:{img["mime"]};base64,{img["b64"]}'}})
                formatted.append({'role': m['role'], 'content': parts})
        else:
            formatted.append({'role': m['role'], 'content': m['content']})
    return formatted, has_images


def local_chat(role, messages, schema=None):
    address = urlsplit(local_endpoint(role.endpoint))
    endpoint = '/api/chat' if role.provider == 'ollama' else '/v1/chat/completions'
    stream_cb = getattr(role, 'stream_reply', None)
    want_stream = stream_cb is not None and schema is None
    outbound, has_images = _format_local_messages(messages, ollama=(role.provider == 'ollama'))
    body = {'model': role.model, 'messages': outbound, 'stream': want_stream}
    if role.provider == 'llamacpp':
        body.update(temperature=0 if schema else 0.24, max_tokens=920, chat_template_kwargs={'enable_thinking': False})
        if schema is not None:
            body['response_format'] = {'type': 'json_schema', 'schema': schema}
    headers = {'Content-Type': 'application/json'}
    if want_stream:
        headers['Accept'] = 'text/event-stream, application/x-ndjson, application/json'
    if role.provider == 'ollama' and role.thinking is not None:
        body['think'] = role.thinking
    if role.api_key_env:
        secret = os.environ.get(role.api_key_env)
        if not secret:
            raise ProviderError(f'角色 {role.id} 缺少模型服务的凭据环境变量。')
        headers['Authorization'] = f'Bearer {secret}'
    if role.provider == 'ollama':
        tag = role.model.lower().rsplit('/', 1)[-1].partition(':')[2]
        if tag == 'cloud' or tag.endswith('-cloud'):
            raise ProviderError('本地模型配置不能使用 Ollama 云端标签。')
        metadata = local_post(address, '/api/show', {'model': role.model}, headers, timeout=10)
        if metadata.get('remote_host') or metadata.get('remote_model'):
            raise ProviderError('该 Ollama 模型指向远程服务，任务内容尚未发送。')
    if want_stream:
        try:
            return local_post_stream(address, endpoint, body, headers, timeout=100,
                                     ollama=(role.provider == 'ollama'), on_delta=stream_cb)
        except ProviderError as exc:
            if has_images and 'HTTP 4' in str(exc):
                raise ProviderError('当前本地模型暂不支持直接识图。请点下方「✦ 智能引擎」切换支持视觉的模型，或改发文字/文档。') from exc
            raise
    try:
        data = local_post(address, endpoint, body, headers, timeout=100)
    except ProviderError as exc:
        if has_images and 'HTTP 4' in str(exc):
            raise ProviderError('当前本地模型暂不支持直接识图。请点下方「✦ 智能引擎」切换支持视觉的模型，或改发文字/文档。') from exc
        raise
    if role.provider == 'ollama':
        metering.reported_model(data.get('model'))
        metering.record(input=data.get('prompt_eval_count'), output=data.get('eval_count'))
    else:
        metering.api_report(data)
    try:
        message = data['message'] if role.provider == 'ollama' else data['choices'][0]['message']
        return message['content']
    except (IndexError, KeyError, TypeError) as exc:
        raise ProviderError('本地模型返回了无法解析的响应。') from exc


def local_chat_step(role, messages, tool_schemas=None):
    """本地模型（Ollama / LM Studio / llama.cpp）原生 Function Calling 单步调用。"""
    if not role.model:
        raise ProviderError(f'角色 {role.id} 没有配置模型名称。')
    endpoint = '/api/chat' if role.provider == 'ollama' else '/v1/chat/completions'
    address = urlsplit(local_endpoint(role.endpoint))
    outbound = []
    has_images = False
    for m in messages:
        if m['role'] == 'tool':
            outbound.append({'role': 'tool', 'content': str(m.get('content', '')),
                             **({'tool_call_id': m.get('tool_call_id', '')} if role.provider != 'ollama' else {})})
        elif m['role'] == 'assistant' and m.get('tool_calls'):
            outbound.append({'role': 'assistant', 'content': m.get('content') or '', 'tool_calls': m['tool_calls']})
        else:
            imgs = m.get('_images') or ()
            if imgs:
                has_images = True
                if role.provider == 'ollama':
                    outbound.append({'role': m['role'], 'content': m['content'], 'images': [img['b64'] for img in imgs]})
                else:
                    parts = [{'type': 'text', 'text': m['content']}]
                    for img in imgs:
                        parts.append({'type': 'image_url', 'image_url': {'url': f'data:{img["mime"]};base64,{img["b64"]}'}})
                    outbound.append({'role': m['role'], 'content': parts})
            else:
                outbound.append({'role': m['role'], 'content': m['content']})
    body = {'model': role.model, 'messages': outbound, 'stream': False}
    if tool_schemas:
        body['tools'] = tool_schemas
    headers = {'Content-Type': 'application/json'}
    if role.api_key_env:
        secret = os.environ.get(role.api_key_env)
        if not secret:
            raise ProviderError(f'角色 {role.id} 缺少模型服务的凭据环境变量。')
        headers['Authorization'] = f'Bearer {secret}'
    if role.provider == 'ollama':
        tag = role.model.lower().rsplit('/', 1)[-1].partition(':')[2]
        if tag == 'cloud' or tag.endswith('-cloud'):
            raise ProviderError('本地模型配置不能使用 Ollama 云端标签。')
        metadata = local_post(address, '/api/show', {'model': role.model}, headers, timeout=10)
        if metadata.get('remote_host') or metadata.get('remote_model'):
            raise ProviderError('该 Ollama 模型指向远程服务，任务内容尚未发送。')
    try:
        data = local_post(address, endpoint, body, headers, timeout=120)
    except ProviderError as exc:
        if has_images and 'HTTP 4' in str(exc):
            from connectors import VisionNotSupportedError
            raise VisionNotSupportedError('当前本地模型暂不支持直接识图。') from exc
        if tool_schemas and 'HTTP 4' in str(exc):
            from connectors import ToolsNotSupportedError
            raise ToolsNotSupportedError('当前本地模型暂不支持原生工具调用。') from exc
        raise
    if role.provider == 'ollama':
        metering.reported_model(data.get('model'))
        metering.record(input=data.get('prompt_eval_count'), output=data.get('eval_count'))
        msg = data.get('message') or {}
    else:
        metering.api_report(data)
        msg = (data.get('choices') or [{}])[0].get('message') or {}
    text = msg.get('content') or ''
    calls = []
    for idx, tc in enumerate(msg.get('tool_calls') or ()):
        fn = (tc or {}).get('function') or {}
        name = str(fn.get('name') or '')
        if not name:
            continue
        raw_args = fn.get('arguments')
        if isinstance(raw_args, dict):
            parsed, raw_str = raw_args, json.dumps(raw_args, ensure_ascii=False)
        else:
            raw_str = str(raw_args or '{}')
            try:
                parsed = json.loads(raw_str)
                if not isinstance(parsed, dict):
                    parsed = {}
            except ValueError:
                parsed = {}
        calls.append({'id': tc.get('id') or f'call_{idx}', 'name': name, 'arguments': parsed, 'raw_arguments': raw_str})
    stream_cb = getattr(role, 'stream_reply', None)
    if stream_cb and isinstance(text, str) and text and not calls:
        stream_cb(text)
    return {'text': text if isinstance(text, str) else '', 'tool_calls': calls}


def local_post_stream(address, endpoint, body, headers, timeout, *, ollama=False, on_delta=None):
    """本地模型（Ollama / LM Studio / llama.cpp）流式读取，兼容非流式 JSON 回退。"""
    conn = http.client.HTTPConnection(address.hostname, address.port, timeout=timeout)
    try:
        conn.request('POST', endpoint, json.dumps(body, ensure_ascii=False).encode('utf-8'), headers)
        response = conn.getresponse()
        if 300 <= response.status < 400:
            raise ProviderError('本地模型请求遇到重定向，连接已停止。')
        if response.status != 200:
            raise ProviderError(f'本地模型返回 HTTP {response.status}。请检查模型名称、加载状态和鉴权。')
        ctype = (response.getheader('Content-Type') or '').lower()
        chunks = []
        last_meta = None
        if ollama:
            total = 0
            while True:
                raw_line = response.readline(131_072)
                if not raw_line:
                    break
                total += len(raw_line)
                if total > 4_000_000:
                    break
                line = raw_line.decode('utf-8', errors='replace').strip()
                if not line:
                    continue
                obj = json.loads(line)
                if not isinstance(obj, dict):
                    continue
                delta = (obj.get('message') or {}).get('content')
                if isinstance(delta, str) and delta:
                    chunks.append(delta)
                    if on_delta:
                        on_delta(delta)
                if obj.get('done'):
                    metering.reported_model(obj.get('model'))
                    metering.record(input=obj.get('prompt_eval_count'), output=obj.get('eval_count'))
                    break
            return ''.join(chunks)
        if 'text/event-stream' in ctype:
            total = 0
            while True:
                raw_line = response.readline(131_072)
                if not raw_line:
                    break
                total += len(raw_line)
                if total > 4_000_000:
                    break
                line = raw_line.decode('utf-8', errors='replace').strip()
                if not line or line.startswith(':') or not line.startswith('data:'):
                    continue
                payload = line[5:].strip()
                if payload == '[DONE]':
                    break
                try:
                    evt = json.loads(payload)
                except ValueError:
                    continue
                if not isinstance(evt, dict):
                    continue
                if evt.get('usage') or evt.get('model'):
                    last_meta = {**(last_meta or {}), **{k: v for k, v in evt.items() if k in ('model', 'usage') and v}}
                choices = evt.get('choices') or []
                if choices and isinstance(choices[0], dict):
                    delta = (choices[0].get('delta') or {}).get('content')
                    if isinstance(delta, str) and delta:
                        chunks.append(delta)
                        if on_delta:
                            on_delta(delta)
            if last_meta:
                metering.api_report(last_meta)
            return ''.join(chunks)
        data = json.loads(response.read(2_000_001))
        if not isinstance(data, dict):
            raise ValueError('expected a JSON object')
        metering.api_report(data)
        text = data['choices'][0]['message']['content']
        if on_delta and isinstance(text, str) and text:
            on_delta(text)
        return text
    except (OSError, http.client.HTTPException) as exc:
        raise ProviderError(f'无法连接本地模型 {address.netloc} 或等待响应超时。') from exc
    except (ValueError, KeyError, IndexError, TypeError) as exc:
        raise ProviderError('本地模型返回了无法解析的响应。') from exc
    finally:
        conn.close()


def local_post(address, endpoint, body, headers, timeout):
    conn = http.client.HTTPConnection(address.hostname, address.port, timeout=timeout)
    try:
        conn.request('POST', endpoint, json.dumps(body, ensure_ascii=False).encode('utf-8'), headers)
        response = conn.getresponse()
        if 300 <= response.status < 400:
            raise ProviderError('本地模型请求遇到重定向，连接已停止。')
        if response.status != 200:
            raise ProviderError(f'本地模型返回 HTTP {response.status}。请检查模型名称、加载状态和鉴权。')
        data = json.loads(response.read(2_000_001))
        if not isinstance(data, dict):
            raise ValueError('expected a JSON object')
        return data
    except (OSError, http.client.HTTPException) as exc:
        raise ProviderError(f'无法连接本地模型 {address.netloc} 或等待响应超时。') from exc
    except ValueError as exc:
        raise ProviderError('本地模型返回了无法解析的响应。') from exc
    finally:
        conn.close()


class ACP:
    def __init__(self, command, cwd, *, arguments=None, name='Antigravity CLI',
                 permission_handler=None, cancel_check=None):
        executable = shutil.which(command) if command else None
        if not executable:
            raise ProviderError(f'找不到 {name}。请安装并检查 PATH。')
        self.name = name
        self.permission_handler = permission_handler
        self.cancel_check = cancel_check
        self.permission_requested = False
        self.permission_denied = False
        self.last_permission_title = ''
        try:
            self.proc = subprocess.Popen(
                [executable, *(arguments or ['acp', '--sandbox', '--disable-telemetry'])], cwd=cwd,
                stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                text=True, encoding='utf-8', errors='replace',
                creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0),
            )
        except OSError as exc:
            raise ProviderError(f'无法启动 {name}。') from exc
        self.inbox = queue.Queue(maxsize=256)
        self.counter = 0
        self.reader = threading.Thread(target=self.read_stdout, daemon=True)
        self.reader.start()

    def read_stdout(self):
        try:
            for line in self.proc.stdout:
                try:
                    packet = json.loads(line)
                    if isinstance(packet, dict):
                        self.inbox.put(packet, timeout=1)
                except ValueError:
                    continue
        except (OSError, queue.Full):
            pass
        finally:
            try:
                self.inbox.put_nowait(None)
            except queue.Full:
                pass

    def send(self, packet):
        try:
            self.proc.stdin.write(json.dumps({'jsonrpc': '2.0', **packet}, ensure_ascii=False) + '\n')
            self.proc.stdin.flush()
        except (OSError, ValueError) as exc:
            raise ProviderError(f'{self.name} 提前退出。') from exc

    def request(self, method, params, on_update=None, timeout=20, *, idle_timeout=None):
        self.counter += 1
        request_id = self.counter
        self.send({'id': request_id, 'method': method, 'params': params})
        now = time.monotonic()
        idle_span = float(idle_timeout if idle_timeout is not None else timeout)
        max_deadline = now + float(timeout)
        idle_deadline = now + idle_span
        while True:
            if self.cancel_check and self.cancel_check():
                raise ProviderError('你已主动停止本次任务。')
            now = time.monotonic()
            remaining = min(max_deadline - now, idle_deadline - now)
            if remaining <= 0:
                raise ProviderError(f'{self.name} 请求超时（{method}）。')
            try:
                packet = self.inbox.get(timeout=min(remaining, 0.25))
            except queue.Empty:
                continue
            if packet is None:
                if self.cancel_check and self.cancel_check():
                    raise ProviderError('你已主动停止本次任务。')
                raise ProviderError(f'{self.name} 提前退出。')
            if 'method' in packet:
                t0 = time.monotonic()
                self.answer_agent(packet, on_update)
                wait_dt = max(0.0, time.monotonic() - t0)
                # 收到流式/工具进展重置空闲超时，且用户点击审批弹窗的等待耗时不计入总超时
                max_deadline += wait_dt
                idle_deadline = time.monotonic() + idle_span
                continue
            if packet.get('id') != request_id:
                continue
            if 'error' in packet:
                error = packet['error']
                if self.name == 'Antigravity CLI' and (verification.marker(str(error.get('message',''))) == verification.HEADER
                        or verification.has_validation_reason(error.get('data'))):
                    raise VerificationRequired()
                if self.name == 'Antigravity CLI' and 'auth' in str(error.get('message', '')).lower():
                    raise ProviderError('Antigravity 需要登录。请先运行 agy acp --login。')
                reason = str(error.get('message', '')).split('\n', 1)[0][:160]
                raise ProviderError(f'{self.name} 返回错误（{method}）：{reason or error.get("code", "未知")}。')
            return packet.get('result') or {}

    def answer_agent(self, packet, on_update):
        method = packet['method']
        if method == 'session/update' and on_update:
            on_update(packet['params'])
        if 'id' not in packet:
            return
        if method == 'session/request_permission':
            params = packet.get('params') or {}
            self.permission_requested = True
            tc = params.get('toolCall') or {}
            self.last_permission_title = str(tc.get('title') or tc.get('kind') or '本机操作')[:140]
            chosen = None
            if self.permission_handler:
                try:
                    chosen = self.permission_handler(params)
                except Exception:
                    chosen = None
            if chosen:
                self.send({'id': packet['id'], 'result': {'outcome': {'outcome': 'selected', 'optionId': chosen}}})
            else:
                self.permission_denied = True
                options = params.get('options') or []
                reject_opt = next(
                    (o.get('optionId') for o in options
                     if isinstance(o, dict) and str(o.get('kind', '')).startswith('reject') and o.get('optionId')),
                    None,
                )
                if reject_opt:
                    self.send({'id': packet['id'], 'result': {'outcome': {'outcome': 'selected', 'optionId': reject_opt}}})
                else:
                    self.send({'id': packet['id'], 'result': {'outcome': {'outcome': 'cancelled'}}})
        else:
            self.send({'id': packet['id'], 'error': {'code': -32601, 'message': 'Method not supported'}})

    def close(self):
        if self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(timeout=3)
            except subprocess.TimeoutExpired:
                self.proc.kill()
                self.proc.wait()
        self.reader.join(timeout=2)
        self.proc.stdin.close()
        self.proc.stdout.close()


def acp_options(set_option, options, model, thinking):
    for categories, value, label in ((('model',), model, '模型'),
                                     (('thought_level', 'thoughtLevel', 'reasoning'), thinking, '思考级别')):
        if value is None:
            continue
        option = next((o for o in options if o.get('category') in categories or o.get('id') in categories), None)
        if not option:
            raise ProviderError(f'Antigravity 会话未提供{label}选择。')
        if option.get('currentValue') == value:
            continue
        values = [item.get('value') for group in option.get('options', [])
                  for item in group.get('options', [group])]
        if value not in values:
            allowed = '、'.join(str(v) for v in values)
            raise ProviderError(f'ACP {label} {value} 不可用。可选值为 {allowed or "空"}。')
        options = set_option(option['id'], value)
    return options


def acp_session(client, cwd, mcp_servers=None):
    init = client.request('initialize', {'protocolVersion': 1, 'clientCapabilities': {},
                                        'clientInfo': {'name': 'local-starbot', 'version': '0.1.0'}})
    if init.get('protocolVersion') != 1:
        raise ProviderError('当前 CLI 未协商到 ACP v1。')
    return client.request('session/new', {'cwd': cwd, 'mcpServers': list(mcp_servers or ())})


def acp_result(chunks):
    text = ''.join(chunks)
    if verification.marker(text) == verification.HEADER:
        raise VerificationRequired()
    if verification.marker(text) == 'your ai credits balance is too low to continue.':
        raise ProviderError('Antigravity 返回点数余额不足。请使用本机操作或切换模型服务。')
    return text


def collect_deliveries(source, output, role_id):
    destination = Path(output)
    if source.resolve() != source or destination.resolve() != destination:
        return
    collected = 0
    for item in source.iterdir():
        if collected >= 8:
            break
        if (not item.is_file() or item.resolve() != item or item.is_symlink()
                or item.suffix.lower() not in TEXT_SUFFIXES | IMAGE_TYPES.keys() or len(item.name) > 130):
            continue
        with item.open('rb') as stream:
            content = stream.read(PREVIEW_LIMIT + 1)
        if len(content) > PREVIEW_LIMIT:
            continue
        destination.mkdir(parents=True, exist_ok=True)
        for name in (item.name, f'{role_id}-{item.name}'):
            try:
                with (destination / name).open('xb') as stream:
                    stream.write(content)
                collected += 1
                break
            except FileExistsError:
                continue


class _PooledACPSession:
    """按 (会话, 角色, 工作区, 权限, 模型) 复用的长驻 ACP 会话，保留官方原生上下文与提示词缓存。"""

    def __init__(self, key, client, session_id, scratch_dir, reported_model):
        self.key = key
        self.client = client
        self.session_id = session_id
        self.scratch_dir = scratch_dir
        self.reported_model = reported_model
        self.lock = threading.Lock()
        self.turns = 0
        self.last_msg_count = 0
        self.last_used = time.monotonic()

    def alive(self) -> bool:
        return self.client.proc.poll() is None

    def close(self):
        try:
            self.client.close()
        except Exception:
            pass
        if self.scratch_dir:
            shutil.rmtree(self.scratch_dir, ignore_errors=True)
            self.scratch_dir = None


class _ACPSessionPool:
    """线程安全的 ACP 进程与会话复用池（LRU 上限 4 个，闲置 240 秒自动回收，进程退出时统一清理）。"""

    MAX_SESSIONS = 4
    IDLE_TTL = 240.0

    def __init__(self):
        self._lock = threading.Lock()
        self._entries: dict[tuple, _PooledACPSession] = {}

    def _evict_expired_locked(self):
        now = time.monotonic()
        stale = [k for k, e in self._entries.items() if (now - e.last_used) > self.IDLE_TTL or not e.alive()]
        for k in stale:
            entry = self._entries.pop(k, None)
            if entry and entry.lock.acquire(blocking=False):
                try:
                    entry.close()
                finally:
                    entry.lock.release()

    def get(self, key):
        with self._lock:
            self._evict_expired_locked()
            entry = self._entries.get(key)
            if entry and entry.alive():
                entry.last_used = time.monotonic()
                return entry
            if entry:
                self._entries.pop(key, None)
                entry.close()
            return None

    def put(self, key, entry: _PooledACPSession):
        evicted = []
        with self._lock:
            self._evict_expired_locked()
            old = self._entries.pop(key, None)
            if old and old is not entry:
                evicted.append(old)
            self._entries[key] = entry
            while len(self._entries) > self.MAX_SESSIONS:
                oldest_k = min(self._entries.keys(), key=lambda k: self._entries[k].last_used)
                if oldest_k == key:
                    break
                evicted.append(self._entries.pop(oldest_k))
        for item in evicted:
            if item.lock.acquire(blocking=False):
                try:
                    item.close()
                finally:
                    item.lock.release()

    def discard(self, key, expected=None):
        with self._lock:
            cur = self._entries.get(key)
            if cur is None or (expected is not None and cur is not expected):
                return
            self._entries.pop(key, None)
        cur.close()

    def close_all(self, session_id=None):
        with self._lock:
            if session_id is None:
                items = list(self._entries.values())
                self._entries.clear()
            else:
                keys = [k for k in self._entries if len(k) > 1 and k[1] == session_id]
                items = [self._entries.pop(k) for k in keys]
        for item in items:
            item.close()


_ACP_POOL = _ACPSessionPool()
atexit.register(_ACP_POOL.close_all)


def close_acp_sessions(session_id=None):
    """释放指定会话或全部缓存中的长驻 ACP 子进程。"""
    _ACP_POOL.close_all(session_id)


def _run_acp_prompt_turn(client, session_id, deliveries, role, messages, *, allow_cu, perm_handler, cancel_check, incremental=False):
    client.permission_handler = perm_handler
    client.cancel_check = cancel_check
    client.permission_requested = False
    client.permission_denied = False
    client.last_permission_title = ''

    if incremental and messages:
        # 复用原生 ACP 会话时，仅增量发送本轮最新用户输入，由官方 CLI 自行维护多轮上下文与提示词缓存
        latest = messages[-1]
        transcript = f'[{latest["role"]}]\n{latest["content"]}'
        img_source = (latest,)
    else:
        transcript = '\n\n'.join(f'[{m["role"]}]\n{m["content"]}' for m in messages)
        img_source = messages
    if role.output_dir:
        deliveries.mkdir(parents=True, exist_ok=True)
        transcript += (f'\n\n如用户要求交付文件，可使用 Antigravity 原生工具在 {deliveries} 保存结果。'
                       '这个目录会在回合完成后收集图片和文本，其他文件按项目权限处理。')

    chunks = []
    streaming = False
    pending = []

    def on_update(packet):
        nonlocal streaming
        update = packet.get('update', {})
        content = update.get('content', {})
        if packet.get('sessionId') != session_id:
            return
        kind = update.get('sessionUpdate')
        if kind == 'agent_message_chunk' and content.get('type') == 'text' and isinstance(content.get('text'), str):
            chunks.append(content['text'])
            if role.stream_reply:
                if streaming:
                    role.stream_reply(content['text'])
                else:
                    pending.append(content['text'])
                    prefix = ''.join(pending)
                    if not verification.HEADER.startswith(verification.marker(prefix)):
                        role.stream_reply(prefix)
                        pending.clear()
                        streaming = True
        elif kind == 'tool_call' and role.native_event:
            title = update.get('title')
            role.native_event('Antigravity · ' + (title[:300] if isinstance(title, str) else '工具调用'))

    prompt_blocks = [{'type': 'text', 'text': transcript}]
    for msg in img_source:
        for img in (msg.get('_images') or ()):
            if img.get('b64') and img.get('mime'):
                prompt_blocks.append({'type': 'image', 'mimeType': img['mime'], 'data': img['b64']})
    response = client.request(
        'session/prompt',
        {'sessionId': session_id, 'prompt': prompt_blocks},
        on_update,
        timeout=1800,
        idle_timeout=300 if allow_cu else 180,
    )
    metering.acp_report(response.get('usage'))
    result = acp_result(chunks)
    if cancel_check and cancel_check():
        raise ProviderError('你已主动停止本次任务。')
    if not result.strip():
        if client.permission_denied:
            if perm_handler is None:
                raise ProviderError(
                    f'该任务尝试执行本机操作（{client.last_permission_title}），但当前未开启「电脑操控」授权。'
                    '请点亮输入框下方的「电脑操控」后再发一次，我会弹窗征得你同意后再执行。'
                )
            raise ProviderError(f'你已拒绝本机操作请求（{client.last_permission_title}），任务已安全中止。')
        if response.get('stopReason') not in ('end_turn', 'max_tokens'):
            raise ProviderError(f'Antigravity 未完成该回合（{response.get("stopReason", "未知")}）。')
        raise ProviderError('模型调用完工具后未生成最终答复，请点击「重试本轮」或换一种描述再试。')
    if response.get('stopReason') not in ('end_turn', 'max_tokens'):
        raise ProviderError(f'Antigravity 未完成该回合（{response.get("stopReason", "未知")}）。')
    if pending and role.stream_reply:
        role.stream_reply(''.join(pending))
    if role.output_dir and deliveries.is_dir():
        collect_deliveries(deliveries, role.output_dir, role.id)
    return result


def acp_chat(role, messages):
    command = os.environ.get('AGY_CLI', 'agy')
    allow_cu = bool(getattr(role, 'allow_computer_use', False))
    perm_handler = getattr(role, 'permission_handler', None)
    cancel_check = getattr(role, 'cancel_check', None)
    mcp_servers = tuple(getattr(role, 'mcp_servers', ()) or ())
    acp_args = ['acp', '--disable-telemetry'] if allow_cu else ['acp', '--sandbox', '--disable-telemetry']
    pool_flag = os.environ.get('AGY_ACP_POOL')
    use_pool = bool(
        role.session_id
        and (pool_flag == '1' or (pool_flag != '0' and 'AGY_CLI' not in os.environ))
    )

    if use_pool:
        pool_key = (
            command, role.session_id, role.id, role.workspace or '',
            allow_cu, role.model or '', str(role.thinking or ''), bool(role.output_dir),
            tuple(m.get('name', '') for m in mcp_servers if isinstance(m, dict)),
        )
        for attempt in range(2):
            entry = _ACP_POOL.get(pool_key)
            reused = entry is not None
            if entry is None:
                scratch_dir = tempfile.mkdtemp(prefix='starry-acp-')
                cwd = role.workspace or scratch_dir
                try:
                    client = ACP(command, cwd, arguments=acp_args, permission_handler=perm_handler, cancel_check=cancel_check)
                except BaseException:
                    shutil.rmtree(scratch_dir, ignore_errors=True)
                    raise
                try:
                    state = acp_session(client, cwd, mcp_servers=mcp_servers)
                    sid = state['sessionId']

                    def set_option(config_id, value):
                        response = client.request('session/set_config_option',
                                                  {'sessionId': sid, 'configId': config_id, 'value': value})
                        return response.get('configOptions', [])

                    options = acp_options(set_option, state.get('configOptions', []), role.model, role.thinking)
                    rep_model = None
                    for option in options:
                        if 'model' in (option.get('category'), option.get('id')):
                            rep_model = option.get('currentValue')
                    entry = _PooledACPSession(pool_key, client, sid, scratch_dir, rep_model)
                    _ACP_POOL.put(pool_key, entry)
                except VerificationRequired as exc:
                    exc.cli_pid = client.proc.pid
                    client.close()
                    shutil.rmtree(scratch_dir, ignore_errors=True)
                    raise
                except BaseException:
                    client.close()
                    shutil.rmtree(scratch_dir, ignore_errors=True)
                    raise

            with entry.lock:
                if not entry.alive():
                    _ACP_POOL.discard(pool_key, entry)
                    if attempt == 0:
                        continue
                    raise ProviderError('Antigravity CLI 会话已断开，请重试。')
                if entry.reported_model:
                    metering.reported_model(entry.reported_model)
                deliveries = Path(entry.scratch_dir).resolve() / 'deliveries'
                incremental = (
                    reused and entry.turns > 0
                    and len(messages) > entry.last_msg_count
                    and messages[-1].get('role') == 'user'
                )
                try:
                    result = _run_acp_prompt_turn(
                        entry.client, entry.session_id, deliveries, role, messages,
                        allow_cu=allow_cu, perm_handler=perm_handler, cancel_check=cancel_check,
                        incremental=incremental,
                    )
                    entry.turns += 1
                    entry.last_msg_count = len(messages)
                    entry.last_used = time.monotonic()
                    return result
                except VerificationRequired as exc:
                    exc.cli_pid = entry.client.proc.pid
                    _ACP_POOL.discard(pool_key, entry)
                    raise
                except ProviderError as exc:
                    had_perm = entry.client.permission_requested
                    _ACP_POOL.discard(pool_key, entry)
                    # 仅在复用的闲置进程尚未触发审批便提前断开时，自动用全新原生会话无感重试一次
                    msg_s = str(exc)
                    if (reused and attempt == 0 and not had_perm
                            and not (cancel_check and cancel_check())
                            and ('提前退出' in msg_s or '会话已断开' in msg_s)):
                        continue
                    raise

    # 无会话标识或测试桩模式：单回合干净启停
    with tempfile.TemporaryDirectory(prefix='starbot-') as scratch:
        cwd = role.workspace or scratch
        deliveries = Path(scratch).resolve() / 'deliveries'
        if role.output_dir:
            deliveries.mkdir()
        client = ACP(command, cwd, arguments=acp_args, permission_handler=perm_handler, cancel_check=cancel_check)
        try:
            state = acp_session(client, cwd, mcp_servers=mcp_servers)
            session_id = state['sessionId']

            def set_option(config_id, value):
                response = client.request('session/set_config_option',
                                          {'sessionId': session_id, 'configId': config_id, 'value': value})
                return response.get('configOptions', [])

            options = acp_options(set_option, state.get('configOptions', []), role.model, role.thinking)
            for option in options:
                if 'model' in (option.get('category'), option.get('id')):
                    metering.reported_model(option.get('currentValue'))
            return _run_acp_prompt_turn(
                client, session_id, deliveries, role, messages,
                allow_cu=allow_cu, perm_handler=perm_handler, cancel_check=cancel_check,
                incremental=False,
            )
        except VerificationRequired as exc:
            exc.cli_pid = client.proc.pid
            raise
        finally:
            client.close()
