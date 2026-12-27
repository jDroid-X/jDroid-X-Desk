"""
jDroid-X-Desk | Minimal Kaggle / Cloud DeskBridge Bootstrap
Downloads (Google Drive or GitHub) and runs colab-relay-service.py + cloudflared.

Zero hardcoded secrets or personal IDs. Configure via Kaggle Secrets or env vars:
  - CLOUDFLARE_TUNNEL_TOKEN  (optional: named tunnel token for permanent desk.jdroid-x.com)
  - GDRIVE_FILE_ID           (optional: Google Drive file ID for colab-relay-service.py)
  - RELAY_SOURCE_URL         (optional: direct raw URL fallback)
  - RELAY_PORT               (optional: default 8088)
"""

import os
import re
import signal
import shutil
import stat
import subprocess
import sys
import time
import urllib.request

DEFAULT_RELAY_URL = (
    "https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main/"
    "jDroid-X-Desk-Dev/DeskBridge/services/colab-relay-service.py"
)
CLOUDFLARED_LINUX_URL = (
    "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-linux-amd64"
)
WORK_DIR = os.path.abspath(os.path.dirname(__file__))
RELAY_SCRIPT = os.path.join(WORK_DIR, "colab-relay-service.py")
TUNNEL_FILE = os.path.join(WORK_DIR, "colab_tunnel.txt")


def _get_secret(name, default=""):
    """Read from environment first, then Kaggle Secrets if available."""
    val = os.environ.get(name, "").strip()
    if val:
        return val
    try:
        from kaggle_secrets import UserSecretsClient  # type: ignore
        return (UserSecretsClient().get_secret(name) or "").strip()
    except Exception:
        return default


def _ensure_relay_script():
    """Locate or fetch colab-relay-service.py: local -> Google Drive -> GitHub."""
    local_candidate = os.path.abspath(os.path.join(WORK_DIR, "..", "services", "colab-relay-service.py"))
    if os.path.isfile(local_candidate):
        print(f"[BRIDGE] Using local relay script: {local_candidate}")
        return local_candidate

    gdrive_id = _get_secret("GDRIVE_FILE_ID")
    if gdrive_id:
        print(f"[BRIDGE] Downloading relay script from Google Drive (id={gdrive_id[:6]}...)...")
        subprocess.run([sys.executable, "-m", "pip", "install", "-q", "gdown"], check=False)
        res = subprocess.run(
            [sys.executable, "-m", "gdown", "--id", gdrive_id, "-O", RELAY_SCRIPT],
            check=False,
        )
        if res.returncode == 0 and os.path.isfile(RELAY_SCRIPT):
            return RELAY_SCRIPT
        print("[WARN] Google Drive download failed; falling back to RELAY_SOURCE_URL.")

    source_url = _get_secret("RELAY_SOURCE_URL", DEFAULT_RELAY_URL)
    print(f"[BRIDGE] Fetching relay script from: {source_url}")
    urllib.request.urlretrieve(source_url, RELAY_SCRIPT)
    if not os.path.isfile(RELAY_SCRIPT):
        raise RuntimeError("Failed to obtain colab-relay-service.py")
    return RELAY_SCRIPT


def _ensure_cloudflared():
    """Locate or download Linux cloudflared binary."""
    existing = shutil.which("cloudflared")
    if existing:
        return existing
    target = os.path.join(WORK_DIR, "cloudflared")
    if not os.path.isfile(target):
        print("[TUNNEL] Downloading cloudflared-linux-amd64...")
        urllib.request.urlretrieve(CLOUDFLARED_LINUX_URL, target)
        os.chmod(target, os.stat(target).st_mode | stat.S_IEXEC)
    return target


def _wait_local_health(port, timeout_sec=15):
    url = f"http://127.0.0.1:{port}/api/relay/status"
    deadline = time.time() + timeout_sec
    while time.time() < deadline:
        try:
            with urllib.request.urlopen(url, timeout=2) as resp:
                if resp.status == 200:
                    print(f"[BRIDGE] Relay healthy on :{port} (HTTP 200)")
                    return True
        except Exception:
            time.sleep(0.5)
    print(f"[WARN] Relay health probe timed out on :{port}")
    return False


def main():
    port = int(_get_secret("RELAY_PORT", "8088") or "8088")
    tunnel_token = _get_secret("CLOUDFLARE_TUNNEL_TOKEN")

    relay_path = _ensure_relay_script()
    cf_bin = _ensure_cloudflared()

    env = os.environ.copy()
    env["PORT"] = str(port)
    env["RELAY_PORT"] = str(port)

    relay_proc = subprocess.Popen([sys.executable, relay_path], env=env, cwd=os.path.dirname(relay_path))
    _wait_local_health(port)

    if tunnel_token:
        print("[TUNNEL] Starting Cloudflare NAMED tunnel (using CLOUDFLARE_TUNNEL_TOKEN)...")
        cf_cmd = [cf_bin, "tunnel", "--no-autoupdate", "run", "--token", tunnel_token]
        cf_proc = subprocess.Popen(cf_cmd)
    else:
        print(f"[TUNNEL] No CLOUDFLARE_TUNNEL_TOKEN set — starting QUICK tunnel -> http://127.0.0.1:{port}")
        cf_cmd = [cf_bin, "tunnel", "--no-autoupdate", "--protocol", "http2", "--url", f"http://127.0.0.1:{port}"]
        cf_proc = subprocess.Popen(cf_cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, bufsize=1)

    def _shutdown(_sig=None, _frame=None):
        print("\n[BRIDGE] Shutting down DeskBridge...")
        for proc in (cf_proc, relay_proc):
            if proc and proc.poll() is None:
                proc.terminate()
        sys.exit(0)

    signal.signal(signal.SIGINT, _shutdown)
    signal.signal(signal.SIGTERM, _shutdown)

    url_re = re.compile(r"https://[a-z0-9-]+\.trycloudflare\.com", re.I)
    published = False
    try:
        if cf_proc.stdout is not None:
            for line in cf_proc.stdout:
                sys.stdout.write(line)
                if not published:
                    m = url_re.search(line)
                    if m:
                        live_url = m.group(0)
                        published = True
                        with open(TUNNEL_FILE, "w", encoding="utf-8") as f:
                            f.write(live_url)
                        print(f"\n[READY] DeskBridge Live URL: {live_url}\n")
        else:
            while cf_proc.poll() is None and relay_proc.poll() is None:
                time.sleep(2)
    finally:
        _shutdown()


if __name__ == "__main__":
    main()
