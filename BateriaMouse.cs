// BateriaMouse: muestra en la bandeja del sistema el % de batería de un mouse
// Logitech inalámbrico (protocolo HID++ 2.0, receptor LIGHTSPEED/Unifying/Bolt).
// Sin dependencias: solo .NET Framework 4 (incluido en Windows) y Win32.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class App
{
    const int PollOk = 5 * 60 * 1000;   // con lectura correcta: cada 5 min
    const int PollRetry = 60 * 1000;    // mouse apagado/dormido: reintenta cada 1 min

    const uint WM_DESTROY = 0x0002, WM_SETTINGCHANGE = 0x001A, WM_TIMER = 0x0113,
               WM_POWERBROADCAST = 0x0218, WM_RBUTTONUP = 0x0205, WM_TRAY = 0x8001;

    static IntPtr hwnd, icon;
    static uint taskbarCreated;
    static readonly WndProc proc = WindowProc;
    static int pct = -1;
    static bool stale = true;

    [STAThread]
    static void Main()
    {
        bool first;
        var mutex = new Mutex(true, "BateriaMouse_HIDPP_SingleInstance", out first);
        if (!first) return;

        SetProcessDPIAware();
        IntPtr inst = GetModuleHandleW(null);
        var wc = new WNDCLASS { lpfnWndProc = proc, hInstance = inst, lpszClassName = "BateriaMouseWnd" };
        RegisterClassW(ref wc);
        hwnd = CreateWindowExW(0, "BateriaMouseWnd", "BateriaMouse", 0, 0, 0, 0, 0,
                               IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
        taskbarCreated = RegisterWindowMessageW("TaskbarCreated");

        Poll();
        MSG m;
        while (GetMessageW(out m, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref m); DispatchMessageW(ref m); }
        GC.KeepAlive(mutex);
    }

    static void Poll()
    {
        int p = Hidpp.ReadBattery();
        if (p >= 0) { pct = p; stale = false; } else stale = true;
        UpdateTray();
        SetTimer(hwnd, (IntPtr)1, p >= 0 ? PollOk : PollRetry, IntPtr.Zero);
        SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
    }

    static IntPtr WindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case WM_TIMER: Poll(); return IntPtr.Zero;
            case WM_SETTINGCHANGE: UpdateTray(); break;              // cambio de tema claro/oscuro
            case WM_POWERBROADCAST:
                if ((int)w == 0x12) SetTimer(h, (IntPtr)1, 5000, IntPtr.Zero); // al volver de suspensión
                return (IntPtr)1;
            case WM_TRAY:
                if ((int)l == WM_RBUTTONUP) ShowMenu();
                return IntPtr.Zero;
            case WM_DESTROY: PostQuitMessage(0); return IntPtr.Zero;
        }
        if (msg == taskbarCreated && msg != 0) UpdateTray();       // explorer se reinició
        return DefWindowProcW(h, msg, w, l);
    }

    static void ShowMenu()
    {
        IntPtr menu = CreatePopupMenu();
        AppendMenuW(menu, 0, (IntPtr)1, "Salir");
        POINT pt; GetCursorPos(out pt);
        SetForegroundWindow(hwnd);
        int cmd = TrackPopupMenu(menu, 0x0100 | 0x0002, pt.x, pt.y, 0, hwnd, IntPtr.Zero);
        PostMessageW(hwnd, 0, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        if (cmd == 1)
        {
            var d = NewData();
            Shell_NotifyIconW(2, ref d);   // NIM_DELETE
            DestroyWindow(hwnd);
        }
    }

    static NOTIFYICONDATA NewData()
    {
        var d = new NOTIFYICONDATA();
        d.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
        d.hWnd = hwnd; d.uID = 1;
        return d;
    }

    static void UpdateTray()
    {
        bool light = false;
        try { object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0); light = v is int && (int)v != 0; }
        catch { }
        int color = stale ? 0x909090 : (light ? 0x000000 : 0xFFFFFF);

        IntPtr old = icon;
        icon = MakeIcon(pct >= 0 ? pct.ToString() : "--", color);

        var d = NewData();
        d.uFlags = 0x1 | 0x2 | 0x4;   // NIF_MESSAGE | NIF_ICON | NIF_TIP
        d.uCallbackMessage = (int)WM_TRAY;
        d.hIcon = icon;
        d.szTip = pct < 0 ? "Mouse: sin conexión"
                : "Batería del mouse: " + pct + "%" + (stale ? " (último valor, sin conexión)" : "");
        if (!Shell_NotifyIconW(1, ref d)) Shell_NotifyIconW(0, ref d);   // NIM_MODIFY, si no existe NIM_ADD
        if (old != IntPtr.Zero) DestroyIcon(old);
    }

    // Dibuja el número con GDI en un bitmap 32bpp y devuelve los píxeles ARGB (alfa a partir del antialias).
    static int[] Render(string text, int rgb, int s)
    {
        byte[] bi = new byte[40];
        BitConverter.GetBytes(40).CopyTo(bi, 0);
        BitConverter.GetBytes(s).CopyTo(bi, 4);
        BitConverter.GetBytes(-s).CopyTo(bi, 8);
        BitConverter.GetBytes((short)1).CopyTo(bi, 12);
        BitConverter.GetBytes((short)32).CopyTo(bi, 14);
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bits;
        IntPtr bmp = CreateDIBSection(dc, bi, 0, out bits, IntPtr.Zero, 0);
        IntPtr oldBmp = SelectObject(dc, bmp);

        IntPtr font = IntPtr.Zero, oldFont = IntPtr.Zero;
        SIZE sz;
        for (int h = s; h >= 6; h--)   // la fuente más grande que quepa a lo ancho
        {
            if (font != IntPtr.Zero) { SelectObject(dc, oldFont); DeleteObject(font); }
            font = CreateFontW(-h, 0, 0, 0, 700, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
            oldFont = SelectObject(dc, font);
            GetTextExtentPoint32W(dc, text, text.Length, out sz);
            if (sz.cx <= s) break;
        }
        SetBkMode(dc, 1);
        SetTextColor(dc, 0xFFFFFF);
        RECT rc = new RECT { right = s, bottom = s };
        DrawTextW(dc, text, -1, ref rc, 0x1 | 0x4 | 0x20 | 0x100);   // CENTER | VCENTER | SINGLELINE | NOCLIP
        GdiFlush();

        int[] px = new int[s * s];
        Marshal.Copy(bits, px, 0, px.Length);
        for (int i = 0; i < px.Length; i++)
        {
            int a = Math.Max(px[i] & 0xFF, Math.Max((px[i] >> 8) & 0xFF, (px[i] >> 16) & 0xFF));
            px[i] = a == 0 ? 0 : (a << 24) | rgb;
        }
        SelectObject(dc, oldFont); DeleteObject(font);
        SelectObject(dc, oldBmp); DeleteObject(bmp); DeleteDC(dc);
        return px;
    }

    static IntPtr MakeIcon(string text, int rgb)
    {
        int s = GetSystemMetrics(49);   // SM_CXSMICON (respeta la escala de pantalla)
        int[] px = Render(text, rgb, s);
        IntPtr color = CreateBitmap(s, s, 1, 32, px);
        IntPtr mask = CreateBitmap(s, s, 1, 1, new byte[((s + 15) / 16) * 2 * s]);
        var ii = new ICONINFO { fIcon = true, hbmMask = mask, hbmColor = color };
        IntPtr ic = CreateIconIndirect(ref ii);
        DeleteObject(color); DeleteObject(mask);
        return ic;
    }

    // ---------------- Win32 ----------------
    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASS { public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; public uint priv; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public int cbSize; public IntPtr hWnd; public int uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string n);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WNDCLASS wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMessageW(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG m);
    [DllImport("user32.dll")] static extern void PostQuitMessage(int c);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, int ms, IntPtr fn);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(IntPtr m, int f, IntPtr id, string s);
    [DllImport("user32.dll")] static extern int TrackPopupMenu(IntPtr m, int f, int x, int y, int r, IntPtr h, IntPtr rc);
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICONINFO ii);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int DrawTextW(IntPtr dc, string s, int n, ref RECT r, int f);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(int msg, ref NOTIFYICONDATA d);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, byte[] bmi, int usage, out IntPtr bits, IntPtr sec, int off);
    [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w, int h, int planes, int bpp, int[] bits);
    [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w, int h, int planes, int bpp, byte[] bits);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int esc, int ori, int weight, int it, int ul, int so, int cs, int op, int cp, int q, int pf, string face);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextExtentPoint32W(IntPtr dc, string s, int n, out SIZE sz);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int m);
    [DllImport("gdi32.dll")] static extern int SetTextColor(IntPtr dc, int c);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
}

// Lectura de batería por HID++ 2.0 (features 0x1004 UNIFIED_BATTERY y 0x1000 BATTERY_STATUS).
static class Hidpp
{
    const int Timeout = 500;
    const byte SwId = 0x0A;

    static string path;          // colección HID++ del receptor que respondió
    static byte dev, feat;       // índice del dispositivo y de la feature de batería
    static ushort featId;

    static IntPtr buf = Marshal.AllocHGlobal(64), ov = Marshal.AllocHGlobal(32),
                  evt = CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);

    // Devuelve 0-100, o -1 si el mouse no responde.
    public static int ReadBattery()
    {
        if (path != null)
        {
            bool fatal;
            int p = Query(out fatal);
            if (p >= 0 || !fatal) return p;
            path = null;
        }
        return Discover();
    }

    static int Query(out bool fatal)
    {
        fatal = true;
        using (var h = Open(path))
        {
            if (h.IsInvalid) return -1;
            bool err;
            byte[] r = Call(h, dev, feat, featId == 0x1004 ? 1 : 0, 0, 0, out err);
            if (r == null) { fatal = err; return -1; }
            fatal = false;
            return Percent(r);
        }
    }

    static int Percent(byte[] r)
    {
        int p = r[4];
        if (featId == 0x1004 && p == 0)   // dispositivos que solo informan nivel
        {
            int lv = r[5];
            p = (lv & 8) != 0 ? 100 : (lv & 4) != 0 ? 50 : (lv & 2) != 0 ? 20 : (lv & 1) != 0 ? 5 : -1;
        }
        return p > 100 ? 100 : p;
    }

    static int Discover()
    {
        foreach (string p in HidPaths())
        {
            using (var h = Open(p))
            {
                if (h.IsInvalid) continue;
                foreach (byte d in new byte[] { 1, 2, 3, 4, 5, 6, 0xFF })
                {
                    foreach (ushort f in new ushort[] { 0x1004, 0x1000 })
                    {
                        bool err;
                        byte[] r = Call(h, d, 0, 0, (byte)(f >> 8), (byte)f, out err);   // IRoot.getFeature
                        if (r == null) { if (!err) break; continue; }                    // sin respuesta: no hay dispositivo
                        if (r[4] == 0) continue;
                        byte fi = r[4];
                        r = Call(h, d, fi, f == 0x1004 ? 1 : 0, 0, 0, out err);
                        if (r == null) continue;
                        path = p; dev = d; feat = fi; featId = f;
                        int pc = Percent(r);
                        if (pc >= 0) return pc;
                    }
                }
            }
        }
        return -1;
    }

    // Envía una petición larga (0x11) y espera la respuesta. err=true si el dispositivo respondió con error.
    static byte[] Call(SafeFileHandle h, byte d, byte fi, int fn, byte p0, byte p1, out bool err)
    {
        err = false;
        byte[] q = new byte[20];
        q[0] = 0x11; q[1] = d; q[2] = fi; q[3] = (byte)((fn << 4) | SwId); q[4] = p0; q[5] = p1;
        Marshal.Copy(q, 0, buf, 20);
        if (!Io(h, true, Timeout)) { err = true; return null; }

        int end = Environment.TickCount + Timeout;
        byte[] a = new byte[20];
        for (int left; (left = end - Environment.TickCount) > 0; )
        {
            if (!Io(h, false, left)) return null;
            Marshal.Copy(buf, a, 0, 20);
            if (a[0] != 0x11 || a[1] != d) continue;
            if (a[2] == fi && a[3] == q[3]) return a;
            if (a[2] == 0xFF && a[3] == fi && a[4] == q[3]) { err = true; return null; }
        }
        return null;
    }

    static bool Io(SafeFileHandle h, bool write, int ms)
    {
        for (int i = 0; i < 32; i++) Marshal.WriteByte(ov, i, 0);
        Marshal.WriteIntPtr(ov, IntPtr.Size == 8 ? 24 : 16, evt);
        bool ok = write ? WriteFile(h, buf, 20, IntPtr.Zero, ov) : ReadFile(h, buf, 20, IntPtr.Zero, ov);
        if (!ok && Marshal.GetLastWin32Error() != 997) return false;   // ERROR_IO_PENDING
        int n;
        if (WaitForSingleObject(evt, ms) != 0)
        {
            CancelIo(h);
            GetOverlappedResult(h, ov, out n, true);
            return false;
        }
        return GetOverlappedResult(h, ov, out n, false) && n > 0;
    }

    static SafeFileHandle Open(string p)
    {
        return CreateFileW(p, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);   // RW, compartido, OVERLAPPED
    }

    // Colecciones HID de Logitech (VID 046D) con página 0xFF00 / uso 0x0002 (reportes HID++ largos).
    static System.Collections.Generic.List<string> HidPaths()
    {
        var list = new System.Collections.Generic.List<string>();
        Guid g; HidD_GetHidGuid(out g);
        IntPtr set = SetupDiGetClassDevsW(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);   // PRESENT | DEVICEINTERFACE
        byte[] did = new byte[IntPtr.Size == 8 ? 32 : 28];
        BitConverter.GetBytes(did.Length).CopyTo(did, 0);
        IntPtr det = Marshal.AllocHGlobal(1024);
        for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, did); i++)
        {
            Marshal.WriteInt32(det, IntPtr.Size == 8 ? 8 : 6);
            int req;
            if (!SetupDiGetDeviceInterfaceDetailW(set, did, det, 1024, out req, IntPtr.Zero)) continue;
            string p = Marshal.PtrToStringUni(det + 4);
            if (p.IndexOf("vid_046d", StringComparison.OrdinalIgnoreCase) < 0) continue;
            using (var h = CreateFileW(p, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                IntPtr pp;
                if (h.IsInvalid || !HidD_GetPreparsedData(h, out pp)) continue;
                byte[] caps = new byte[64];
                HidP_GetCaps(pp, caps);
                HidD_FreePreparsedData(pp);
                if (BitConverter.ToUInt16(caps, 2) == 0xFF00 && BitConverter.ToUInt16(caps, 0) == 0x0002) list.Add(p);
            }
        }
        Marshal.FreeHGlobal(det);
        SetupDiDestroyDeviceInfoList(set);
        return list;
    }

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, byte[] caps);
    [DllImport("setupapi.dll")] static extern IntPtr SetupDiGetClassDevsW(ref Guid g, IntPtr e, IntPtr h, int f);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, byte[] did);
    [DllImport("setupapi.dll")] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr s, byte[] did, IntPtr buf, int size, out int req, IntPtr dev);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFileW(string n, uint acc, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, int n, IntPtr read, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr b, int n, IntPtr wr, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out int n, bool wait);
    [DllImport("kernel32.dll")] static extern bool CancelIo(SafeFileHandle h);
    [DllImport("kernel32.dll")] static extern IntPtr CreateEventW(IntPtr a, bool manual, bool init, IntPtr name);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr h, int ms);
}
