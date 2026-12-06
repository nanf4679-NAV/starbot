"""Desktop workspace tools and one-time approval for changes or execution."""

from base64 import b64encode
from codecs import getincrementaldecoder
from dataclasses import dataclass, field
from itertools import islice
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import threading
from uuid import uuid4


TOOL_NAMES = {'list': '查看目录', 'read': '读取文本', 'write': '写入文本',
              'open': '打开文件或目录', 'powershell': '执行 PowerShell'}
MUTATING = {'write', 'open', 'powershell'}
TEXT_LIMIT = 64_000
RESULT_LIMIT = 14_000
WIN_DEVICE = re.compile(r'^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(?:\.|$)', re.IGNORECASE)


class ToolError(ValueError):
    pass


@dataclass(frozen=True)
class Action:
    request: dict
    target: Path

    @property
    def label(self):
        return TOOL_NAMES[self.request['op']]

    def preview(self):
        return {'label': self.label, 'target': str(self.target), 'tool': self.request.copy()}


class Workspace:
    def __init__(self, root):
        try:
            self.root = Path(root).resolve(strict=True)
        except (ValueError, OSError, RuntimeError) as exc:
            raise ToolError('工作目录不存在或无法访问。') from exc
        if not self.root.is_dir() or str(self.root).startswith('\\\\'):
            raise ToolError('请选择本机磁盘上的工作目录。')

    def resolve(self, name, exists):
        if not isinstance(name, str) or not name or len(name) > 450:
            raise ToolError('请提供工作目录内的相对路径。')
        pieces = name.replace('\\', '/').split('/')
        if name != '.' and any(not part or part in ('.', '..') or part.endswith(('.', ' '))
                               or WIN_DEVICE.match(part) or any(c in ':*?"<>|' or ord(c) < 32 for c in part)
                               for part in pieces):
            raise ToolError('只允许工作目录内的相对路径。')
        try:
            candidate = (self.root / Path(*pieces)).resolve(strict=exists)
        except (OSError, RuntimeError, ValueError) as exc:
            raise ToolError('工作目录里找不到该路径。') from exc
        if not candidate.is_relative_to(self.root):
            raise ToolError('目标超出了选定的工作目录。')
        return candidate

    def prepare(self, request):
        if not isinstance(request, dict) or not isinstance(request.get('op'), str) or request['op'] not in TOOL_NAMES:
            raise ToolError('未知的本机工具。')
        op = request['op']
        schema = {'list': {'path'}, 'read': {'path'}, 'write': {'path', 'text', 'overwrite'},
                  'open': {'path'}, 'powershell': {'script'}}
        if set(request) - {'op'} - schema[op]:
            raise ToolError('本机工具收到未知参数。')
        data = {'op': op}
        if op == 'powershell':
            script = request.get('script')
            if not isinstance(script, str) or not script.strip() or len(script) > 4000 or '\0' in script:
                raise ToolError('PowerShell 命令需有 1–4000 字符。')
            return Action({**data, 'script': script}, self.root)
        name = request.get('path', '.' if op == 'list' else None)
        target = self.resolve(name, exists=op != 'write')
        data['path'] = name
        if op == 'write':
            value = request.get('text')
            overwrite = request.get('overwrite', False)
            if not isinstance(value, str) or len(value.encode('utf-8')) > TEXT_LIMIT or type(overwrite) is not bool:
                raise ToolError('写入需提供 UTF-8 文本（最多 64 KB）和有效的覆盖选项。')
            if not target.parent.is_dir() or (target.exists() and (not overwrite or not target.is_file())):
                raise ToolError('父目录必须存在。覆盖已有普通文件需明确选择覆盖。')
            data.update(text=value, overwrite=overwrite)
        if op == 'read' and not target.is_file():
            raise ToolError('读取目标必须是普通文件。')
        if op == 'list' and not target.is_dir():
            raise ToolError('请指定目录。')
        return Action(data, target)

    def execute(self, action, *, output=None):
        op = action.request['op']
        checked = self.prepare(action.request)
        if checked.target != action.target:
            raise ToolError('批准后目标路径发生变化，请重新提交。')
        target = checked.target
        try:
            if op == 'list':
                entries = sorted(islice(target.iterdir(), 201), key=lambda entry: entry.name.casefold())
                lines = [entry.name + ('/' if entry.is_dir() else '') for entry in entries[:200]]
                if len(entries) > 200:
                    lines.append('（仅显示前 200 项）')
                return '\n'.join(lines) or '目录为空。'
            if op == 'read':
                with target.open('rb') as source:
                    data = source.read(TEXT_LIMIT + 1)
                if len(data) > TEXT_LIMIT:
                    raise ToolError('文件超过 64 KB 文本读取上限。')
                encoding = 'utf-16' if data.startswith((b'\xff\xfe', b'\xfe\xff')) else 'utf-8-sig'
                text = data.decode(encoding)
                if '\0' in text:
                    raise ToolError('该文件看起来不是普通文本。')
                return text or '文件为空。'
            if op == 'write':
                atomic_write(target, action.request['text'], action.request['overwrite'])
                return f'已写入 {target.relative_to(self.root)}。'
            if op == 'open':
                if not hasattr(os, 'startfile'):
                    raise ToolError('打开本机文件需要 Windows。')
                os.startfile(target)
                return f'已交给 Windows 打开 {target.relative_to(self.root)}。'
            return powershell(target, action.request['script'], output=output)
        except UnicodeError as exc:
            raise ToolError('文件不是支持的 UTF-8 或 UTF-16 文本。') from exc
        except OSError as exc:
            raise ToolError(f'本机操作失败（{exc.strerror or exc.__class__.__name__}）。') from exc


def atomic_write(target, content, overwrite):
    with tempfile.NamedTemporaryFile(dir=target.parent, mode='w', encoding='utf-8', newline='', delete=False) as stream:
        scratch = Path(stream.name)
    try:
        scratch.write_bytes(content.encode('utf-8'))
        if overwrite:
            os.replace(scratch, target)
        elif os.name == 'nt':
            scratch.rename(target)
        else:
            os.link(scratch, target)
    finally:
        scratch.unlink(missing_ok=True)


def powershell(cwd, script, *, output=None):
    if os.name != 'nt':
        raise ToolError('此操作需要 Windows PowerShell。')
    system = Path(os.environ.get('SystemRoot', 'C:/Windows')) / 'System32'
    executable = system / 'WindowsPowerShell/v1.0/powershell.exe'
    init = ('[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)\n'
            "$ProgressPreference = 'SilentlyContinue'\n")
    encoded = b64encode((init + script).encode('utf-16-le')).decode('ascii')
    with subprocess.Popen([str(executable), '-NoProfile', '-NonInteractive', '-EncodedCommand', encoded],
                          cwd=cwd, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW) as process:
        kept = bytearray()
        clipped = threading.Event()

        def drain():
            decode = getincrementaldecoder('utf-8')(errors='replace')
            try:
                while chunk := process.stdout.read1(4096):
                    remaining = RESULT_LIMIT - len(kept)
                    visible = chunk[:remaining]
                    kept.extend(visible)
                    if output and visible:
                        output(decode.decode(visible))
                    if len(chunk) > remaining:
                        clipped.set()
                if output:
                    output(decode.decode(b'', final=True))
            except (OSError, ValueError):
                pass

        reader = threading.Thread(target=drain, daemon=True)
        reader.start()
        try:
            code = process.wait(timeout=25)
        except subprocess.TimeoutExpired as exc:
            try:
                subprocess.run([str(system / 'taskkill.exe'), '/PID', str(process.pid), '/T', '/F'],
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=4,
                               creationflags=subprocess.CREATE_NO_WINDOW, check=False)
            except (OSError, subprocess.TimeoutExpired):
                pass
            if process.poll() is None:
                process.kill()
            raise ToolError('PowerShell 等待超过 25 秒，已停止等待并终止命令。') from exc
        reader.join(timeout=0.7)
    output = kept.decode('utf-8', errors='replace').strip()
    if clipped.is_set():
        output += '\n（输出已截断）'
    if code:
        raise ToolError(f'PowerShell 退出代码 {code}。\n{output}')
    return output or 'PowerShell 执行成功，无文本输出。'


@dataclass
class Approval:
    id: str
    action: Action | None
    role: str
    preview_data: dict | None = None
    decision: bool | None = None
    resolved: threading.Event = field(default_factory=threading.Event)

    def preview(self):
        if self.preview_data is not None:
            return self.preview_data
        return self.action.preview() if self.action else {'label': '本机操作', 'target': '', 'tool': {}}


class Toolbox:
    def __init__(self, config, default=None):
        self.config = Path(config)
        self.lock = threading.Lock()
        self.approvals = {}
        self.auto_approved_runs = set()
        self.cancelled_runs = set()
        self.permissions = None
        self.checkpoints = None
        self.root = None
        try:
            if self.config.is_file():
                self.root = Workspace(json.loads(self.config.read_text(encoding='utf-8'))['workspace']).root
        except (OSError, ValueError, TypeError, KeyError):
            pass
        if self.root is None and default is not None:
            default.mkdir(parents=True, exist_ok=True)
            self.root = Workspace(default).root

    def choose(self, root):
        workspace = Workspace(root)
        with self.lock:
            self.config.parent.mkdir(parents=True, exist_ok=True)
            atomic_write(self.config, json.dumps({'workspace': str(workspace.root)}, ensure_ascii=False), True)
            self.root = workspace.root
        return str(workspace.root)

    def current(self):
        with self.lock:
            return str(self.root) if self.root else ''

    def snapshot(self):
        root = self.current()
        if not root:
            raise ToolError('请先在桌面窗口选择工作目录。')
        return Workspace(root)

    def pending(self, run_id):
        with self.lock:
            entry = next((v for v in self.approvals.get(run_id, {}).values() if v.decision is None), None)
            if entry:
                return {'id': entry.id, 'role': entry.role, **entry.preview()}
        return None

    def set_auto_approve(self, run_id, enabled=True):
        with self.lock:
            if enabled:
                self.auto_approved_runs.add(run_id)
            else:
                self.auto_approved_runs.discard(run_id)

    def is_auto_approved(self, run_id):
        with self.lock:
            return run_id in self.auto_approved_runs

    def cancel_run(self, run_id):
        with self.lock:
            self.cancelled_runs.add(run_id)
            for entry in self.approvals.get(run_id, {}).values():
                if entry.decision is None:
                    entry.decision = False
                    entry.resolved.set()

    def is_cancelled(self, run_id):
        with self.lock:
            return run_id in self.cancelled_runs

    def clear_run_state(self, run_id):
        with self.lock:
            self.auto_approved_runs.discard(run_id)
            self.cancelled_runs.discard(run_id)

    def decide(self, run_id, approval_id, allowed, approve_all=False):
        with self.lock:
            if not isinstance(run_id, str) or not isinstance(approval_id, str) or type(allowed) is not bool:
                raise ToolError('审批参数无效。')
            entry = self.approvals.get(run_id, {}).get(approval_id)
            if not entry or entry.decision is not None:
                raise ToolError('这条审批已处理或已过期。')
            if allowed and approve_all:
                self.auto_approved_runs.add(run_id)
            entry.decision = allowed
            entry.resolved.set()

    def require_approval(self, run_id, role_id, label, target, detail, tool_payload, log, *, category='', script=''):
        """通用审批网关：供内置工具链、浏览器交互、外部 MCP 与 Computer Use 复用，并联动分级权限策略与审计日志。"""
        if self.is_cancelled(run_id):
            raise ToolError('任务已被用户手动停止。')
        _emit = log if callable(log) else (lambda *_a: None)
        preview = {'label': label, 'target': target, 'detail': detail, 'preview': detail, 'tool': tool_payload}
        _emit(role_id, 'tool_request', json.dumps(preview, ensure_ascii=False, indent=2))
        if self.is_auto_approved(run_id):
            _emit('user', 'tool_approved', f'自动放行：{label}')
            if self.permissions:
                self.permissions.record_audit(run_id=run_id, role=role_id, category=category or 'auto', action=label, target=target, decision='auto_allowed', detail='本轮已开启全部放行')
            return
        if self.permissions and category:
            allowed_by_policy, reason = self.permissions.should_auto_allow(category, script=script, target=target)
            if allowed_by_policy:
                _emit('user', 'tool_approved', f'策略放行：{label}（{reason}）')
                self.permissions.record_audit(run_id=run_id, role=role_id, category=category, action=label, target=target, decision='policy_allowed', detail=reason)
                return
        entry = Approval(uuid4().hex, None, role_id, preview_data=preview)
        with self.lock:
            self.approvals.setdefault(run_id, {})[entry.id] = entry
        entry.resolved.wait(timeout=180)
        with self.lock:
            pending = self.approvals.get(run_id, {})
            pending.pop(entry.id, None)
            if not pending:
                self.approvals.pop(run_id, None)
        if self.is_cancelled(run_id):
            _emit('user', 'tool_denied', '任务已被用户手动停止。')
            if self.permissions:
                self.permissions.record_audit(run_id=run_id, role=role_id, category=category or 'mutating', action=label, target=target, decision='cancelled', detail='用户停止任务')
            raise ToolError('任务已被用户手动停止。')
        if not entry.decision:
            reason = '已拒绝本机操作。' if entry.decision is False else '审批等待超时。'
            _emit('user', 'tool_denied', reason)
            if self.permissions:
                self.permissions.record_audit(run_id=run_id, role=role_id, category=category or 'mutating', action=label, target=target, decision='denied', detail=reason)
            raise ToolError(reason)
        _emit('user', 'tool_approved', f'批准：{label}')
        if self.permissions:
            self.permissions.record_audit(run_id=run_id, role=role_id, category=category or 'mutating', action=label, target=target, decision='user_approved', detail=detail[:200])

    def run(self, run_id, role_id, workspace, action, log, *, output=None):
        op = action.request['op']
        log(role_id, 'tool_request', json.dumps(action.preview(), ensure_ascii=False, indent=2))
        if op in MUTATING:
            if self.is_cancelled(run_id):
                raise ToolError('任务已被用户手动停止。')
            cat = 'workspace_write' if op == 'write' else 'shell' if op == 'powershell' else 'desktop_input'
            script_txt = action.request.get('script', '') if op == 'powershell' else ''
            policy_ok, policy_reason = (
                self.permissions.should_auto_allow(cat, script=script_txt, target=str(action.target))
                if self.permissions else (False, '')
            )
            if self.is_auto_approved(run_id):
                log('user', 'tool_approved', f'自动放行：{action.label}')
                if self.permissions:
                    self.permissions.record_audit(run_id=run_id, role=role_id, category=cat, action=action.label, target=str(action.target), decision='auto_allowed', detail='本轮全部放行')
            elif policy_ok:
                log('user', 'tool_approved', f'策略放行：{action.label}（{policy_reason}）')
                if self.permissions:
                    self.permissions.record_audit(run_id=run_id, role=role_id, category=cat, action=action.label, target=str(action.target), decision='policy_allowed', detail=policy_reason)
            else:
                entry = Approval(uuid4().hex, action, role_id)
                with self.lock:
                    self.approvals.setdefault(run_id, {})[entry.id] = entry
                entry.resolved.wait(timeout=180)
                with self.lock:
                    pending = self.approvals.get(run_id, {})
                    pending.pop(entry.id, None)
                    if not pending:
                        self.approvals.pop(run_id, None)
                if not entry.decision:
                    reason = '已拒绝本机操作。' if entry.decision is False else '审批等待超时。'
                    log('user', 'tool_denied', reason)
                    if self.permissions:
                        self.permissions.record_audit(run_id=run_id, role=role_id, category=cat, action=action.label, target=str(action.target), decision='denied', detail=reason)
                    raise ToolError(reason)
                log('user', 'tool_approved', f'批准：{action.label}')
                if self.permissions:
                    self.permissions.record_audit(run_id=run_id, role=role_id, category=cat, action=action.label, target=str(action.target), decision='user_approved', detail=script_txt[:200])
        before_exists = False
        before_bytes = None
        if op == 'write' and self.checkpoints is not None:
            try:
                before_exists = action.target.is_file()
                if before_exists:
                    before_bytes = action.target.read_bytes()
            except OSError:
                before_exists = False
                before_bytes = None
        log(role_id, 'tool_running', action.label)
        result = workspace.execute(action, output=output)
        if op == 'write' and self.checkpoints is not None:
            try:
                diff_rec = self.checkpoints.record_file_change(
                    run_id=run_id, role_id=role_id, workspace_root=workspace.root,
                    target_path=action.target, before_exists=before_exists, before_bytes=before_bytes,
                    after_text=action.request.get('text', ''), summary=f'写入 {action.request.get("path", "")}',
                )
                log(role_id, 'file_diff', json.dumps(diff_rec, ensure_ascii=False))
            except Exception:
                pass
        if len(result) > RESULT_LIMIT:
            result = result[:RESULT_LIMIT] + '\n（输出已截断）'
        log(role_id, 'tool_result', result)
        return result
