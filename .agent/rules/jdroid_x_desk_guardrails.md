---
trigger: model_decision
description: Guardrails for building, probing, and debugging jDroid-X-Desk (prevents CS0016 exe locks, hanging stream_bin probes, and stale relay fallbacks).
---

# jDroid-X-Desk Build & Debug Guardrails

1. **Pre-Build Process Check:** Never run `compile_native.bat` while `jDroid-X-Desk.exe` is running. Check `Get-Process jDroid-X-Desk -ErrorAction SilentlyContinue` first; stop/wait for exit before compiling.
2. **Never Hang on Stream Endpoints:** Never run `Invoke-WebRequest` or `Invoke-RestMethod` on `/api/relay/stream_bin/*` without a short `-TimeoutSec` and bounded read, as `stream_bin` is a persistent stream. Probe `/api/ping`, `/api/version`, and `/api/discovered-desks` instead.
3. **Verify Binary Parity:** After any `.cs` edit, confirm `/api/version` (`exeSize` / timestamp) on the target machine matches the newly compiled `jDroid-X-Desk.exe` before debugging runtime behavior.
4. **No Manual Network Workarounds:** Do not ask the user to manually edit relay URLs or firewall rules per-session when the root cause is in `LanDiscoveryEngine`, `EmbeddedRelayServer`, or `MainForm.GetRelayCandidateUrls`.
