---
name: jDroid-X-Desk_skills
description: End-to-end diagnostic, build, and multi-device latency/input verification runbook for jDroid-X-Desk (HTML, Mini, and Desk modes).
---

# jDroid-X-Desk Operational & Verification Skill (`jDroid-X-Desk_skills`)

## 1. Fresh-Start Service & Relay Verification
1. Verify `jDroid-X-Desk.exe` is running independently (`Get-Process jDroid-X-Desk`) and bound to `0.0.0.0:8088` (`netstat -ano | findstr :8088`).
2. Verify `server.js` (`7700`) and `cloudflared` (`desk.jdroid-x.com`) independently:
   - `curl.exe -s --max-time 3 http://127.0.0.1:8088/api/version`
   - `curl.exe -s --max-time 3 https://desk.jdroid-x.com/api/relay/ping`
   - `curl.exe -s --max-time 3 https://desk.jdroid-x.com/api/relay/devices`
3. Verify LAN discovery (`http://127.0.0.1:8088/api/discovered-desks`) separates `endpoint` (`http://192.168.x.x:8088`) from `tunnelUrl` (`https://...trycloudflare.com`) and skips `169.254.x.x` APIPA IPs.

## 2. Direct-LAN Auto-Switch & Stream Check
1. Confirm `SendRemoteConnectSignal` passes `viewerLanUrl` (`http://<desk1Ip>:8088`) inside `session_start`.
2. Probe `http://127.0.0.1:8088/api/relay/frame_bin?targetId=<desk2Id>` with `curl.exe --max-time 3` to confirm `200 OK` (LAN path) vs `https://desk.jdroid-x.com/api/relay/frame_bin` (Cloud fallback).

## 3. Multi-Device & Input Parity Check (HTML / Mini / Desk)
- **Mouse Sync:** Confirm `SmartFit` letterboxing matches `MapCanvasToRemote` and `frameW`/`frameH` are attached on every mouse/wheel event.
- **Keyboard Sync:** Verify single arrow press moves once (`25ms` dedup) and fast typing preserves order.
- **Release Gate:** Update `Native/AssemblyInfo.cs` + `version.json` (`exeSize`, `sha256`), compile with `compile_native.bat`, verify Authenticode `Valid`, and clean runtime noise (`database.json`, `windows_rdp.yaml`) before committing.
