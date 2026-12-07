"""Read-only Codex app-server client. No token file or private HTTP API access."""
import json, os, queue, shutil, subprocess, threading, time
from dataclasses import dataclass
from pathlib import Path

@dataclass(frozen=True)
class Window:
    remaining: float
    reset: int | None


def parse_limits(result):
    bucket = (result.get('rateLimitsByLimitId') or {}).get('codex') or result.get('rateLimits') or {}
    if bucket.get('limitId') not in (None, 'codex'):
        return {}
    windows = {}
    for name in ('primary', 'secondary'):
        w = bucket.get(name) or {}
        minutes, used, reset = w.get('windowDurationMins'), w.get('usedPercent'), w.get('resetsAt')
        if minutes in (300, 10080) and isinstance(used, (int, float)) and not isinstance(used, bool) and 0 <= used <= 100:
            windows['5H' if minutes == 300 else '7D'] = Window(100 - used, reset if isinstance(reset, int) else None)
    return windows


def command():
    override = os.environ.get('CODEX_MONITOR_CLI')
    path = override or shutil.which('codex.exe') or shutil.which('codex') or shutil.which('codex.cmd')
    if not path:
        raise RuntimeError('Codex CLI not found. Install it and sign in, or set CODEX_MONITOR_CLI.')
    if os.name == 'nt' and Path(path).suffix.lower() in ('.cmd', '.bat'):
        # npm shims are batch files. Prefer the real executable if present.
        root = Path(path).parent / 'node_modules' / '@openai' / 'codex'
        import platform
        arch = 'aarch64' if platform.machine().lower() in ('arm64', 'aarch64') else 'x86_64'
        candidates = [root / 'vendor' / f'{arch}-pc-windows-msvc' / 'codex' / 'codex.exe',
                      root / 'node_modules' / ('@openai/codex-win32-' + ('arm64' if arch == 'aarch64' else 'x64')) / 'vendor' / f'{arch}-pc-windows-msvc' / 'codex' / 'codex.exe']
        for exe in candidates:
            if exe.is_file(): return [str(exe), 'app-server']
        # Call the trusted local npm shim, with fixed arguments only.
        return [os.environ.get('COMSPEC', 'cmd.exe'), '/d', '/c', str(path), 'app-server']
    return [str(path), 'app-server']


def fetch(timeout=20, argv=None):
    proc = subprocess.Popen(argv or command(), stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                            stderr=subprocess.DEVNULL, text=True, encoding='utf-8', errors='replace',
                            bufsize=1, creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
    messages = queue.Queue()
    def reader():
        try:
            for line in proc.stdout:
                try: messages.put(json.loads(line))
                except ValueError: pass
        finally: messages.put(None)
    thread = threading.Thread(target=reader, daemon=True); thread.start()
    deadline = time.monotonic() + timeout
    def send(obj):
        proc.stdin.write(json.dumps(obj) + '\n'); proc.stdin.flush()
    def receive(id):
        while True:
            remaining = deadline - time.monotonic()
            if remaining <= 0: raise TimeoutError('Codex app-server timed out.')
            try: msg = messages.get(timeout=remaining)
            except queue.Empty: raise TimeoutError('Codex app-server timed out.') from None
            if msg is None: raise RuntimeError('Codex app-server closed the connection.')
            if not isinstance(msg, dict) or msg.get('id') != id or 'method' in msg: continue
            if 'error' in msg: raise RuntimeError('Codex rejected the request. Check CLI version and ChatGPT login.')
            if 'result' in msg: return msg['result']
    try:
        send({'id': 0, 'method': 'initialize', 'params': {'clientInfo': {'name': 'kesila_codex_monitor', 'title': 'Kesila Codex Monitor', 'version': '0.1.0'}}})
        receive(0)
        send({'method': 'initialized', 'params': {}})
        send({'id': 1, 'method': 'account/rateLimits/read'})
        result = parse_limits(receive(1))
        if not result: raise RuntimeError('No 5-hour or weekly quota returned. Check ChatGPT login and plan.')
        return result
    finally:
        try: proc.stdin.close()
        except OSError: pass
        try: proc.wait(timeout=1)
        except subprocess.TimeoutExpired:
            # On Windows, a .cmd shim can spawn a child; terminate its process tree.
            if os.name == 'nt':
                subprocess.run(['taskkill', '/PID', str(proc.pid), '/T', '/F'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW, check=False)
            else: proc.kill()
            proc.wait(timeout=5)
        thread.join(timeout=1)
        proc.stdout.close()
