"""星穹小伴纯标准库实时联网搜索模块。

零第三方依赖，按顺序尝试国内友好的公开检索源（Bing CN → DuckDuckGo HTML → 维基百科中文），
严格控制超时与内容净化，仅在用户主动开启「🌐 联网搜索」且非离线隐私模式时触发。
"""

from datetime import datetime
import html
import json
import re
from urllib.error import URLError
from urllib.parse import parse_qs, quote_plus, unquote, urlparse
from urllib.request import Request, urlopen


USER_AGENT = (
    'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 '
    '(KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36'
)
TAG_RE = re.compile(r'<[^>]+>')
SPACE_RE = re.compile(r'\s+')


def _clean_html(raw: str) -> str:
    txt = TAG_RE.sub(' ', raw or '')
    txt = html.unescape(txt)
    return SPACE_RE.sub(' ', txt).strip()


def _http_get(url: str, timeout: float = 5.5) -> str:
    req = Request(url, headers={
        'User-Agent': USER_AGENT,
        'Accept-Language': 'zh-CN,zh;q=0.9,en;q=0.7',
        'Accept': 'text/html,application/json;q=0.9,*/*;q=0.8',
    })
    with urlopen(req, timeout=timeout) as resp:
        data = resp.read(700_000)
        return data.decode('utf-8', errors='replace')


def _parse_bing_html(page: str, limit: int) -> list[dict]:
    results = []
    seen = set()
    for block in re.findall(r'<li[^>]*class="[^"]*b_algo[^"]*"[^>]*>(.*?)</li>', page, re.DOTALL | re.IGNORECASE):
        m_link = re.search(r'<h2[^>]*>\s*<a[^>]*href="([^"]+)"[^>]*>(.*?)</a>', block, re.DOTALL | re.IGNORECASE)
        if not m_link:
            continue
        url = html.unescape(m_link.group(1)).strip()
        title = _clean_html(m_link.group(2))
        if not url.startswith(('http://', 'https://')) or not title or url in seen:
            continue
        m_snip = re.search(r'<p[^>]*>(.*?)</p>', block, re.DOTALL | re.IGNORECASE)
        snippet = _clean_html(m_snip.group(1)) if m_snip else ''
        seen.add(url)
        results.append({'title': title[:120], 'url': url[:300], 'snippet': snippet[:260]})
        if len(results) >= limit:
            break
    return results


def _parse_ddg_html(page: str, limit: int) -> list[dict]:
    results = []
    seen = set()
    blocks = re.split(r'<div[^>]*class="[^"]*result\b[^"]*"[^>]*>', page, flags=re.IGNORECASE)[1:]
    for block in blocks:
        m_link = re.search(r'<a[^>]*class="[^"]*result__a[^"]*"[^>]*href="([^"]+)"[^>]*>(.*?)</a>', block, re.DOTALL | re.IGNORECASE)
        if not m_link:
            continue
        raw_href = html.unescape(m_link.group(1)).strip()
        if 'uddg=' in raw_href:
            parsed = parse_qs(urlparse(raw_href).query)
            url = unquote(parsed.get('uddg', [''])[0])
        else:
            url = raw_href
        title = _clean_html(m_link.group(2))
        if not url.startswith(('http://', 'https://')) or not title or url in seen:
            continue
        m_snip = re.search(r'class="[^"]*result__snippet[^"]*"[^>]*>(.*?)</(?:a|div)>', block, re.DOTALL | re.IGNORECASE)
        snippet = _clean_html(m_snip.group(1)) if m_snip else ''
        seen.add(url)
        results.append({'title': title[:120], 'url': url[:300], 'snippet': snippet[:260]})
        if len(results) >= limit:
            break
    return results


def _search_bing(query: str, limit: int, timeout: float) -> list[dict]:
    url = f'https://cn.bing.com/search?q={quote_plus(query)}&setlang=zh-Hans&ensearch=0'
    return _parse_bing_html(_http_get(url, timeout=timeout), limit)


def _search_ddg(query: str, limit: int, timeout: float) -> list[dict]:
    url = f'https://html.duckduckgo.com/html/?q={quote_plus(query)}'
    return _parse_ddg_html(_http_get(url, timeout=timeout), limit)


def _search_wiki(query: str, limit: int, timeout: float) -> list[dict]:
    url = (
        'https://zh.wikipedia.org/w/api.php?action=query&list=search&format=json'
        f'&srlimit={max(1, min(6, limit))}&srsearch={quote_plus(query)}'
    )
    data = json.loads(_http_get(url, timeout=timeout))
    hits = (data.get('query') or {}).get('search') or []
    out = []
    for item in hits[:limit]:
        title = str(item.get('title') or '').strip()
        if not title:
            continue
        out.append({
            'title': title[:120],
            'url': f'https://zh.wikipedia.org/wiki/{quote_plus(title)}',
            'snippet': _clean_html(str(item.get('snippet') or ''))[:260],
        })
    return out


def search_web(query: str, *, limit: int = 5, timeout: float = 5.5) -> list[dict]:
    """执行实时联网搜索，依次降级尝试可用引擎，永不因单源网络失败抛未捕获异常。"""
    q = SPACE_RE.sub(' ', str(query or '')).strip()[:200]
    if not q:
        return []
    limit = max(1, min(8, int(limit)))
    for engine in (_search_bing, _search_ddg, _search_wiki):
        try:
            items = engine(q, limit, timeout)
            if items:
                return items
        except (URLError, OSError, TimeoutError, ValueError):
            continue
    return []


def format_search_context(query: str, results: list[dict]) -> str:
    """将联网结果整理为紧凑清晰的参考资料块注入模型上下文。"""
    today = datetime.now().strftime('%Y-%m-%d')
    if not results:
        return ''
    lines = [
        f'【实时联网检索结果（检索日期：{today} · 关键词：{query[:80]}）】',
        '请结合以下最新实时资料准确回答用户，涉及最新数据或新闻时自然注明参考来源名称：',
    ]
    for idx, item in enumerate(results, 1):
        title = item.get('title') or '网页资料'
        snip = item.get('snippet') or ''
        url = item.get('url') or ''
        lines.append(f'{idx}. {title}\n   摘要：{snip}\n   链接：{url}')
    return '\n'.join(lines)
