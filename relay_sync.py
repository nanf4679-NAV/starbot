"""PC-side background sync, heartbeat lease, and offline-queued task claimer."""

import base64
from hashlib import sha256
import http.client
import json
import logging
import os
from pathlib import Path
import ssl
import threading
import time
from urllib.parse import urlsplit

from configuration import protect
from connectors import https_endpoint
from engine import RequestError
from machine import atomic_write
from relay_server import DOMESTIC_PROVIDERS


def _seal(secret: str) -> str:
    if not secret:
        return ''
    raw = secret.encode('utf-8')
    if os.name == 'nt':
        return 'dpapi:' + base64.b64encode(protect(raw)).decode('ascii')
    return 'b64:' + base64.b64encode(raw).decode('ascii')


def _unseal(stored: str) -> str:
    if not stored:
        return ''
    if stored.startswith('dpapi:'):
        return protect(base64.b64decode(stored[6:]), decrypt=True).decode('utf-8')
    if stored.startswith('b64:'):
        return base64.b64decode(stored[4:]).decode('utf-8')
    return ''


class RelaySync:
    """Keep a remote standby server synchronized with non-local conversations and claim PC tasks."""

    def __init__(self, workbench, data_dir: Path, *, tablets=None, allow_http=False, interval=0.9):
        self.workbench = workbench
        self.data_dir = Path(data_dir)
        self.tablets = tablets
        self.allow_http = allow_http
        self.interval = interval
        self.path = self.data_dir / 'relay_client.json'
        self.lock = threading.RLock()
        self.stop_event = threading.Event()
        self.wake_event = threading.Event()
        self.pushed_rev = 0
        self.pulled_rev = 0
        self.connected = False
        self.last_error = ''
        self.server_model = None
        self.tablet_token = ''
        self.config = self._load()
        self.pushed_rev = int(self.config.get('pushed_rev') or 0)
        self.pulled_rev = int(self.config.get('pulled_rev') or 0)
        self._thread = None

    def _load(self):
        if self.path.is_file():
            try:
                saved = json.loads(self.path.read_text('utf-8'))
                return {
                    'enabled': bool(saved.get('enabled')),
                    'server_url': str(saved.get('server_url') or ''),
                    'server_pin': str(saved.get('server_pin') or '').lower(),
                    'sync_token': _unseal(str(saved.get('sync_token') or '')),
                    'tablet_token': _unseal(str(saved.get('tablet_token') or '')),
                    'pushed_rev': int(saved.get('pushed_rev') or 0) if isinstance(saved.get('pushed_rev'), int) else 0,
                    'pulled_rev': int(saved.get('pulled_rev') or 0) if isinstance(saved.get('pulled_rev'), int) else 0,
                }
            except (OSError, ValueError):
                pass
        return {'enabled': False, 'server_url': '', 'server_pin': '', 'sync_token': '', 'tablet_token': '', 'pushed_rev': 0, 'pulled_rev': 0}

    def _save(self):
        with self.lock:
            payload = {
                'enabled': self.config['enabled'],
                'server_url': self.config['server_url'],
                'server_pin': self.config['server_pin'],
                'sync_token': _seal(self.config['sync_token']),
                'tablet_token': _seal(self.tablet_token or self.config.get('tablet_token', '')),
                'pushed_rev': int(self.pushed_rev),
                'pulled_rev': int(self.pulled_rev),
            }
            self.data_dir.mkdir(parents=True, exist_ok=True)
            atomic_write(self.path, json.dumps(payload, ensure_ascii=False, indent=2) + '\n', True)

    def start(self):
        with self.lock:
            if self._thread and self._thread.is_alive():
                return
            self.stop_event.clear()
            self._thread = threading.Thread(target=self._loop, name='agy-relay-sync', daemon=True)
            self._thread.start()

    def close(self):
        self.stop_event.set()
        self.wake_event.set()
        with self.lock:
            enabled = self.config.get('enabled') and self.config.get('server_url') and self.config.get('sync_token')
        if enabled:
            try:
                self._request('POST', '/api/sync/goodbye', {}, timeout=1.8)
            except Exception:
                pass
        if self._thread:
            self._thread.join(timeout=2.0)

    def nudge(self):
        self.wake_event.set()

    def _parse_url(self, url: str):
        clean = (url or '').strip().rstrip('/')
        parsed = urlsplit(clean)
        if parsed.scheme == 'http' and (self.allow_http or parsed.hostname in ('127.0.0.1', 'localhost')):
            if not parsed.hostname or parsed.username is not None or parsed.query or parsed.fragment:
                raise RequestError('服务器地址无效。')
            return clean, parsed
        https_endpoint(clean)
        return clean, parsed

    def _request(self, method: str, path: str, payload=None, *, url_override=None, token_override=None, pin_override=None, timeout=10.0):
        with self.lock:
            base_url = url_override if url_override is not None else self.config['server_url']
            token = token_override if token_override is not None else self.config['sync_token']
            pin = (pin_override if pin_override is not None else self.config['server_pin']).strip().lower()
        clean, parsed = self._parse_url(base_url)
        full_path = (parsed.path.rstrip('/') + path) if parsed.path else path
        headers = {'X-Relay-Token': token, 'Accept': 'application/json'}
        raw_body = None
        if payload is not None:
            raw_body = json.dumps(payload, ensure_ascii=False).encode('utf-8')
            headers['Content-Type'] = 'application/json'

        if parsed.scheme == 'http':
            conn = http.client.HTTPConnection(parsed.hostname, parsed.port or 80, timeout=timeout)
        else:
            if pin:
                ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
                ctx.minimum_version = ssl.TLSVersion.TLSv1_2
                ctx.check_hostname = False
                ctx.verify_mode = ssl.CERT_NONE
            else:
                ctx = ssl.create_default_context()
            conn = http.client.HTTPSConnection(parsed.hostname, parsed.port or 443, timeout=timeout, context=ctx)
        try:
            # Verify pinned TLS certificate right after TLS handshake BEFORE transmitting any auth header or body!
            if parsed.scheme == 'https':
                conn.connect()
                if pin:
                    der = conn.sock.getpeercert(binary_form=True) if conn.sock else None
                    actual = sha256(der).hexdigest() if der else ''
                    if actual != pin:
                        raise RequestError('服务器 TLS 证书指纹不匹配。')
            conn.request(method, full_path, raw_body, headers)
            resp = conn.getresponse()
            body = resp.read(5_000_000)
            data = json.loads(body) if body else {}
            if resp.status >= 400:
                raise RequestError(data.get('error') or f'服务器返回 HTTP {resp.status}。')
            return data
        except RequestError:
            raise
        except (OSError, http.client.HTTPException, ValueError) as exc:
            raise RequestError(f'无法连接接力服务器：{exc}') from exc
        finally:
            conn.close()

    def tablet_fallback(self):
        with self.lock:
            if not (self.config['enabled'] and self.config['server_url']):
                return None
            token = self.tablet_token or self.config.get('tablet_token', '')
            return {
                'url': self.config['server_url'],
                'pin': self.config['server_pin'],
                'tablet_token': token,
                'connected': self.connected,
            }

    def status(self):
        with self.lock:
            return {
                'enabled': self.config['enabled'],
                'server_url': self.config['server_url'],
                'server_pin': self.config['server_pin'],
                'has_token': bool(self.config['sync_token']),
                'connected': self.connected,
                'error': self.last_error,
                'tablet_token': self.tablet_token or self.config.get('tablet_token', ''),
                'server_model': self.server_model,
                'domestic_providers': {
                    k: {'name': v['name'], 'endpoint': v['endpoint'], 'model': v['model'], 'models': list(v.get('models') or ())}
                    for k, v in DOMESTIC_PROVIDERS.items()
                },
            }

    def control(self, action='status', payload=None):
        payload = payload if isinstance(payload, dict) else {}
        if action == 'status':
            return self.status()
        if action == 'disable':
            try:
                if self.config.get('enabled') and self.config.get('server_url') and self.config.get('sync_token'):
                    self._request('POST', '/api/sync/goodbye', {}, timeout=2.0)
            except RequestError:
                pass
            with self.lock:
                self.config['enabled'] = False
                self.connected = False
                self.last_error = ''
                self._save()
            return self.status()
        if action == 'connect':
            url = str(payload.get('server_url') or '').strip()
            clean, _ = self._parse_url(url)
            pin = str(payload.get('server_pin') or '').strip().lower().replace(':', '')
            if pin and (len(pin) != 64 or any(c not in '0123456789abcdef' for c in pin)):
                raise RequestError('证书指纹需为 64 位十六进制 SHA-256（使用域名正规 HTTPS 证书时留空即可）。')
            with self.lock:
                token = str(payload.get('sync_token') or '').strip() or self.config.get('sync_token', '')
            if not token:
                raise RequestError('请填写服务器打印的同步密钥 (Sync Token)。')
            probe = self._request('GET', '/api/sync/status', url_override=clean, token_override=token, pin_override=pin, timeout=6.0)
            with self.lock:
                if clean != self.config.get('server_url'):
                    self.pushed_rev = 0
                    self.pulled_rev = 0
                self.config.update(enabled=True, server_url=clean, server_pin=pin, sync_token=token)
                self.tablet_token = str(probe.get('tablet_token') or '')
                self.config['tablet_token'] = self.tablet_token
                self.server_model = probe.get('server_model')
                self.connected = True
                self.last_error = ''
                self._save()
            self.start()
            self.sync_once()
            return self.status()
        if action == 'server_model':
            with self.lock:
                if not (self.config['enabled'] and self.config['server_url'] and self.config['sync_token']):
                    raise RequestError('请先连接接力服务器，再保存服务器端模型配置。')
            updated = self._request('POST', '/api/sync/server-model', {
                'provider': payload.get('provider'),
                'endpoint': payload.get('endpoint'),
                'model': payload.get('model'),
                'key': payload.get('key', ''),
            }, timeout=8.0)
            with self.lock:
                self.server_model = updated
            return self.status()
        if action == 'fetch_models':
            with self.lock:
                if not (self.config['enabled'] and self.config['server_url'] and self.config['sync_token']):
                    raise RequestError('请先连接接力服务器，再拉取可用模型列表。')
            return self._request('POST', '/api/sync/fetch-models', {
                'provider': payload.get('provider'),
                'endpoint': payload.get('endpoint'),
                'key': payload.get('key', ''),
            }, timeout=16.0)
        raise RequestError('未知的接力设置操作。')

    def _roles_snapshot(self):
        return [
            {
                'id': r.id,
                'name': r.name,
                'description': r.description,
                'system': r.system,
                'avatar': r.avatar,
                'tools': list(r.tools),
                'provider': r.provider,
                'model': r.model,
                'thinking': r.thinking,
            }
            for r in self.workbench.roles.values()
        ]

    def sync_once(self):
        with self.lock:
            if not (self.config['enabled'] and self.config['server_url'] and self.config['sync_token']):
                return
            pushed = self.pushed_rev
            pulled = self.pulled_rev

        # 1. Renew PC online heartbeat lease FIRST so large history catch-up never blocks heartbeat!
        devices = {}
        if self.tablets is not None:
            with self.tablets.lock:
                devices = dict(self.tablets.devices)
        beat = self._request('POST', '/api/sync/heartbeat', {
            'roles': self._roles_snapshot(),
            'devices': devices,
        }, timeout=6.0)
        server_rev = int(beat.get('rev') or 0)
        with self.lock:
            if beat.get('tablet_token'):
                self.tablet_token = beat['tablet_token']
            if beat.get('server_model'):
                self.server_model = beat['server_model']
            # If server database was wiped/recreated (rev == 0), reset cursors so full state re-syncs
            if server_rev == 0 and (self.pushed_rev > 0 or self.pulled_rev > 0):
                self.pushed_rev = 0
                self.pulled_rev = 0
                pushed = 0
                pulled = 0
            self.connected = True
            self.last_error = ''

        # 2. Push local deltas in bounded chunks (<= 1.2 MB each, well under server's 4 MB cap)
        batches = self.workbench.store.export_sync_batches(pushed, for_server=True, max_bytes=1_200_000)
        progress_changed = False
        for batch in batches:
            if batch['groups'] or batch['sessions'] or batch['runs'] or batch.get('tombstones'):
                self._request('POST', '/api/sync/push', batch, timeout=15.0)
            with self.lock:
                if batch['rev'] > self.pushed_rev:
                    self.pushed_rev = batch['rev']
                    progress_changed = True
        if progress_changed:
            self._save()

        # 3. Pull server deltas (and apply tombstones/runs)
        if server_rev > pulled:
            remote = self._request('GET', f'/api/sync/pull?after={pulled}', timeout=12.0)
            self.workbench.store.import_sync(remote, local_host='desktop', artifact_root=self.workbench.artifact_root)
            with self.lock:
                new_pulled = max(self.pulled_rev, int(remote.get('rev') or 0))
                if new_pulled != self.pulled_rev:
                    self.pulled_rev = new_pulled
                    self._save()

        # 4. Claim PC-only deferred tasks atomically
        if beat.get('has_pending'):
            claimed = self._request('POST', '/api/sync/claim', {}, timeout=6.0).get('runs') or []
            if claimed:
                self.workbench.store.import_sync({'runs': claimed}, local_host='desktop', artifact_root=self.workbench.artifact_root)
                for item in claimed:
                    if isinstance(item, dict) and item.get('id'):
                        self.workbench.resume_for_pc(item['id'])

    def _loop(self):
        while not self.stop_event.is_set():
            try:
                self.sync_once()
            except Exception as exc:
                logging.debug('Relay sync cycle error', exc_info=True)
                with self.lock:
                    self.connected = False
                    self.last_error = str(exc)
            self.wake_event.wait(timeout=self.interval)
            self.wake_event.clear()
