---
name: jdroid-x-desk-diagnostics
description: Non-blocking diagnostic runbook for tracing jDroid-X-Desk P2P/LAN/Tunnel connection failures between Desk1 and Desk2.
---

# jDroid-X-Desk Connection Diagnostics

1. **Check Local Relay & Build Version:**
   - Query `http://127.0.0.1:8088/api/ping` and `http://127.0.0.1:8088/api/version`.
2. **Inspect Discovered Peers & Signaling:**
   - Query `http://127.0.0.1:8088/api/discovered-desks` and `/api/signaling/directory`.
   - Verify whether `endpoint` is a LAN IP (`http://192.168.x.x:8088`) or was overwritten by a `trycloudflare.com` tunnel URL.
3. **Probe Candidate Endpoints (Timeout <= 4s):**
   - Test LAN IP `/api/ping`, discovered `tunnelUrl + "/api/ping"`, `colab_tunnel.txt`, and `https://desk.jdroid-x.com/api/ping`.
4. **Check Recent Session Logs:**
   - Inspect `database.json` (`sessions`, `logs`) and `debug_trace.log` for `SESSION_ATTEMPT` and `sourceIp`.
