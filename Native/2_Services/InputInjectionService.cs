// ==============================================================================
// [Variables]            : _instance, _hostSupremacyEnabled, _localOverrideUntilTick, _lastInjectedTick, _lastInjectedX, _lastInjectedY
// [Constants]            : INPUT_MOUSE, INPUT_KEYBOARD, MOUSEEVENTF_*, KEYEVENTF_*, SM_*VIRTUALSCREEN, HOST_SUPREMACY_COOLDOWN_MS
// [Dependencies]         : System, System.Drawing, System.Runtime.InteropServices, System.Windows.Forms, user32.dll, sas.dll
// [Integration Points]   : MainForm.InputAndHost.cs, MainForm.cs, SessionElevationService.cs
// [Hardcode to Valuebase]: Virtual desktop bounds resolved dynamically via GetSystemMetrics
// [Optimized Performance]: Atomic SendInput batches; zero desktop handle leaks; 1.5s local override cooldown
// ==============================================================================

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace JDroidXDesk.Native
{
    /// <summary>
    /// Senior Dynamic OOPS Win32 Input Injection Engine.
    /// Replaces legacy mouse_event/keybd_event with atomic SendInput, multi-monitor
    /// VIRTUALDESK normalization, extended-key scan code mapping, Unicode typing,
    /// SendSAS (Ctrl+Alt+Del), and Host Input Supremacy (local operator priority).
    /// </summary>
    public sealed class InputInjectionService
    {
        private static readonly InputInjectionService _instance = new InputInjectionService();
        public static InputInjectionService Instance { get { return _instance; } }

        private const int INPUT_MOUSE = 0;
        private const int INPUT_KEYBOARD = 1;

        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        private const uint MOUSEEVENTF_XDOWN = 0x0080;
        private const uint MOUSEEVENTF_XUP = 0x0100;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint MOUSEEVENTF_HWHEEL = 0x1000;
        private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
        private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;

        private const uint MAPVK_VK_TO_VSC = 0;

        private const int SM_XVIRTUALSCREEN = 76;
        private const int SM_YVIRTUALSCREEN = 77;
        private const int SM_CXVIRTUALSCREEN = 78;
        private const int SM_CYVIRTUALSCREEN = 79;

        private const int HOST_SUPREMACY_COOLDOWN_MS = 1500;
        private const int LOCAL_MOUSE_OVERRIDE_DELTA_PX = 20;

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public int type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
            [FieldOffset(0)]
            public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("sas.dll", SetLastError = true)]
        private static extern void SendSAS([MarshalAs(UnmanagedType.Bool)] bool asUser);

        private readonly object _injectLock = new object();
        private bool _hostSupremacyEnabled = true;
        private int _localOverrideUntilTick = 0;
        private int _lastInjectedTick = 0;
        private int _lastInjectedX = -1;
        private int _lastInjectedY = -1;

        private InputInjectionService()
        {
        }

        public bool HostSupremacyEnabled
        {
            get { return _hostSupremacyEnabled; }
            set { _hostSupremacyEnabled = value; }
        }

        public bool IsLocalOverrideActive()
        {
            if (!_hostSupremacyEnabled) return false;
            int now = Environment.TickCount;
            if (_localOverrideUntilTick != 0 && unchecked(_localOverrideUntilTick - now) > 0) return true;
            _localOverrideUntilTick = 0;

            try
            {
                if (_lastInjectedX >= 0 && _lastInjectedY >= 0)
                {
                    POINT pt;
                    if (GetCursorPos(out pt))
                    {
                        int dx = Math.Abs(pt.X - _lastInjectedX);
                        int dy = Math.Abs(pt.Y - _lastInjectedY);
                        int elapsedSinceInject = unchecked(now - _lastInjectedTick);
                        if (elapsedSinceInject > 80 && (dx > LOCAL_MOUSE_OVERRIDE_DELTA_PX || dy > LOCAL_MOUSE_OVERRIDE_DELTA_PX))
                        {
                            LASTINPUTINFO lii = new LASTINPUTINFO();
                            lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                            if (GetLastInputInfo(ref lii))
                            {
                                int sinceLastInput = unchecked(now - (int)lii.dwTime);
                                if (sinceLastInput < 400)
                                {
                                    _localOverrideUntilTick = unchecked(now + HOST_SUPREMACY_COOLDOWN_MS);
                                    return true;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private static void ToVirtualDesktopCoords(int screenX, int screenY, out int normX, out int normY)
        {
            int vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
            int vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
            int vw = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
            int vh = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));

            normX = (int)Math.Round(((double)(screenX - vx) * 65535.0) / Math.Max(1, vw - 1));
            normY = (int)Math.Round(((double)(screenY - vy) * 65535.0) / Math.Max(1, vh - 1));
            if (normX < 0) normX = 0; else if (normX > 65535) normX = 65535;
            if (normY < 0) normY = 0; else if (normY > 65535) normY = 65535;
        }

        private void ExecuteWithActiveDesktop(Action action)
        {
            lock (_injectLock)
            {
                IntPtr hDesk = IntPtr.Zero;
                bool attached = SessionElevationService.Instance.TryAttachToInputDesktop(out hDesk);
                try
                {
                    action();
                }
                finally
                {
                    if (attached)
                    {
                        SessionElevationService.Instance.RestoreDefaultDesktop(hDesk);
                    }
                }
            }
        }

        public bool InjectMouse(int screenX, int screenY, string action, string button = "Left", int wheelDelta = 0)
        {
            if (IsLocalOverrideActive()) return false;

            int normX, normY;
            ToVirtualDesktopCoords(screenX, screenY, out normX, out normY);

            ExecuteWithActiveDesktop(() =>
            {
                var list = new System.Collections.Generic.List<INPUT>();
                list.Add(MakeMouseInput(normX, normY, 0, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));

                string act = (action ?? "move").ToLowerInvariant();
                string btn = (button ?? "left").ToLowerInvariant();

                if (act == "down")
                {
                    uint flag; uint data;
                    GetMouseFlags(btn, true, out flag, out data);
                    list.Add(MakeMouseInput(normX, normY, data, flag | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                }
                else if (act == "up")
                {
                    uint flag; uint data;
                    GetMouseFlags(btn, false, out flag, out data);
                    list.Add(MakeMouseInput(normX, normY, data, flag | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                }
                else if (act == "click")
                {
                    uint downF, upF, data;
                    GetMouseFlags(btn, true, out downF, out data);
                    GetMouseFlags(btn, false, out upF, out data);
                    list.Add(MakeMouseInput(normX, normY, data, downF | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                    list.Add(MakeMouseInput(normX, normY, data, upF | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                }
                else if (act == "dblclick")
                {
                    uint downF, upF, data;
                    GetMouseFlags(btn, true, out downF, out data);
                    GetMouseFlags(btn, false, out upF, out data);
                    list.Add(MakeMouseInput(normX, normY, data, downF | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                    list.Add(MakeMouseInput(normX, normY, data, upF | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                    SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
                    list.Clear();
                    Thread.Sleep(30);
                    list.Add(MakeMouseInput(normX, normY, data, downF | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                    list.Add(MakeMouseInput(normX, normY, data, upF | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK));
                }
                else if (act == "wheel")
                {
                    list.Add(MakeMouseInput(normX, normY, unchecked((uint)wheelDelta), MOUSEEVENTF_WHEEL));
                }
                else if (act == "hwheel")
                {
                    list.Add(MakeMouseInput(normX, normY, unchecked((uint)wheelDelta), MOUSEEVENTF_HWHEEL));
                }

                if (list.Count > 0)
                {
                    uint sent = SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
                    if (sent == 0)
                    {
                        try
                        {
                            SetCursorPos(screenX, screenY);
                            if (act == "down")
                            {
                                uint f; uint d;
                                GetMouseFlags(btn, true, out f, out d);
                                mouse_event(f, 0, 0, d, UIntPtr.Zero);
                            }
                            else if (act == "up")
                            {
                                uint f; uint d;
                                GetMouseFlags(btn, false, out f, out d);
                                mouse_event(f, 0, 0, d, UIntPtr.Zero);
                            }
                            else if (act == "click")
                            {
                                uint df, uf, d;
                                GetMouseFlags(btn, true, out df, out d);
                                GetMouseFlags(btn, false, out uf, out d);
                                mouse_event(df, 0, 0, d, UIntPtr.Zero);
                                mouse_event(uf, 0, 0, d, UIntPtr.Zero);
                            }
                            else if (act == "wheel")
                            {
                                mouse_event(MOUSEEVENTF_WHEEL, 0, 0, unchecked((uint)wheelDelta), UIntPtr.Zero);
                            }
                        }
                        catch { }
                    }
                }

                _lastInjectedX = screenX;
                _lastInjectedY = screenY;
                _lastInjectedTick = Environment.TickCount;
            });

            return true;
        }

        public bool InjectKey(ushort vk, bool isKeyUp)
        {
            if (IsLocalOverrideActive()) return false;

            ExecuteWithActiveDesktop(() =>
            {
                INPUT input = MakeKeyInput(vk, isKeyUp);
                uint sent = SendInput(1, new INPUT[] { input }, Marshal.SizeOf(typeof(INPUT)));
                if (sent == 0)
                {
                    try
                    {
                        uint flags = (IsExtendedKey(vk) ? KEYEVENTF_EXTENDEDKEY : 0) | (isKeyUp ? KEYEVENTF_KEYUP : 0);
                        keybd_event((byte)vk, (byte)MapVirtualKey(vk, MAPVK_VK_TO_VSC), flags, UIntPtr.Zero);
                    }
                    catch { }
                }
                _lastInjectedTick = Environment.TickCount;
            });
            return true;
        }

        public bool InjectKeyCombo(params ushort[] virtualKeys)
        {
            if (virtualKeys == null || virtualKeys.Length == 0) return false;
            if (IsLocalOverrideActive()) return false;

            ExecuteWithActiveDesktop(() =>
            {
                var list = new System.Collections.Generic.List<INPUT>(virtualKeys.Length * 2);
                for (int i = 0; i < virtualKeys.Length; i++)
                {
                    list.Add(MakeKeyInput(virtualKeys[i], false));
                }
                for (int i = virtualKeys.Length - 1; i >= 0; i--)
                {
                    list.Add(MakeKeyInput(virtualKeys[i], true));
                }
                SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
                _lastInjectedTick = Environment.TickCount;
            });
            return true;
        }

        public bool InjectUnicodeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (IsLocalOverrideActive()) return false;

            ExecuteWithActiveDesktop(() =>
            {
                var list = new System.Collections.Generic.List<INPUT>(text.Length * 2);
                foreach (char ch in text)
                {
                    INPUT down = new INPUT();
                    down.type = INPUT_KEYBOARD;
                    down.u.ki.wVk = 0;
                    down.u.ki.wScan = ch;
                    down.u.ki.dwFlags = KEYEVENTF_UNICODE;
                    list.Add(down);

                    INPUT up = new INPUT();
                    up.type = INPUT_KEYBOARD;
                    up.u.ki.wVk = 0;
                    up.u.ki.wScan = ch;
                    up.u.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
                    list.Add(up);
                }
                if (list.Count > 0)
                {
                    SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
                    _lastInjectedTick = Environment.TickCount;
                }
            });
            return true;
        }

        public bool TrySendCtrlAltDel()
        {
            try
            {
                SendSAS(false);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static INPUT MakeMouseInput(int normX, int normY, uint mouseData, uint flags)
        {
            INPUT input = new INPUT();
            input.type = INPUT_MOUSE;
            input.u.mi.dx = normX;
            input.u.mi.dy = normY;
            input.u.mi.mouseData = mouseData;
            input.u.mi.dwFlags = flags;
            return input;
        }

        private static INPUT MakeKeyInput(ushort vk, bool isKeyUp)
        {
            INPUT input = new INPUT();
            input.type = INPUT_KEYBOARD;
            input.u.ki.wVk = vk;
            input.u.ki.wScan = (ushort)MapVirtualKey(vk, MAPVK_VK_TO_VSC);
            uint flags = 0;
            if (IsExtendedKey(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
            if (isKeyUp) flags |= KEYEVENTF_KEYUP;
            input.u.ki.dwFlags = flags;
            return input;
        }

        private static bool IsExtendedKey(ushort vk)
        {
            // Navigation, modifiers, Numpad Divide/Enter, Win, PrintScreen, Pause
            switch (vk)
            {
                case 0x21: // PageUp
                case 0x22: // PageDown
                case 0x23: // End
                case 0x24: // Home
                case 0x25: // Left
                case 0x26: // Up
                case 0x27: // Right
                case 0x28: // Down
                case 0x2C: // PrintScreen
                case 0x2D: // Insert
                case 0x2E: // Delete
                case 0x5B: // LWin
                case 0x5C: // RWin
                case 0x5D: // Apps
                case 0x6F: // Divide
                case 0x90: // NumLock
                case 0xA3: // RControl
                case 0xA5: // RMenu (AltGr)
                    return true;
                default:
                    return false;
            }
        }

        private static void GetMouseFlags(string btn, bool down, out uint flag, out uint data)
        {
            data = 0;
            if (btn == "right")
            {
                flag = down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP;
            }
            else if (btn == "middle")
            {
                flag = down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP;
            }
            else if (btn == "x1")
            {
                flag = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP;
                data = 1;
            }
            else if (btn == "x2")
            {
                flag = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP;
                data = 2;
            }
            else
            {
                flag = down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP;
            }
        }
    }
}
