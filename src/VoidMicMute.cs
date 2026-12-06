// VoidMicMute: turns the Corsair VOID v2 multifunction (play/pause) button into a mic mute toggle.
// Only Play/Pause that comes from the headset is captured; other devices' media keys pass through.
using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class VoidMicMute
{
    const string HEADSET_HW = "VID_1B1C&PID_2A08";   // Corsair VOID WIRELESS v2
    const string MIC_NAME_MATCH = "VOID";              // capture endpoint friendly name contains this
    const int VK_MEDIA_PLAY_PAUSE = 0xB3;
    static readonly IntPtr MAGIC = (IntPtr)0x564F4944;  // marks our own re-injected keys

    static string logPath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "VoidMicMute.log");
    static bool debug = false;
    static IntPtr hook = IntPtr.Zero;
    static LowLevelKeyboardProc hookProc = HookCallback;
    static MsgWindow win;
    static long lastHeadsetTick = -100000;
    static long lastToggleTick = -100000;

    [STAThread]
    static void Main(string[] args)
    {
        foreach (var a in args) if (a == "--debug") debug = true;
        bool created;
        var mutex = new Mutex(true, "VoidMicMute_SingleInstance", out created);
        if (!created) return;

        win = new MsgWindow();
        var rid = new RAWINPUTDEVICE[1];
        rid[0].usUsagePage = 0x0C; rid[0].usUsage = 0x01;   // consumer control
        rid[0].dwFlags = 0x00000100;                         // RIDEV_INPUTSINK
        rid[0].hwndTarget = win.Handle;
        if (!RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
            Log("RegisterRawInputDevices failed: " + Marshal.GetLastWin32Error());

        using (var p = Process.GetCurrentProcess())
        using (var m = p.MainModule)
            hook = SetWindowsHookEx(13, hookProc, GetModuleHandle(m.ModuleName), 0);
        Log("started, hook=" + hook);
        Application.Run();
        UnhookWindowsHookEx(hook);
        GC.KeepAlive(mutex);
    }

    static void Log(string s)
    {
        if (!debug) return;
        try { File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine); } catch { }
    }

    // Drains any queued WM_INPUT so we know whether the headset just sent something.
    static void DrainRawInput()
    {
        MSG msg;
        while (PeekMessage(out msg, win.Handle, 0x00FF, 0x00FF, 1)) HandleRawInput(msg.lParam);
    }

    internal static void HandleRawInput(IntPtr lParam)
    {
        uint size = 0;
        uint hdr = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
        GetRawInputData(lParam, 0x10000003, IntPtr.Zero, ref size, hdr);
        if (size == 0) return;
        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(lParam, 0x10000003, buf, ref size, hdr) != size) return;
            var h = (RAWINPUTHEADER)Marshal.PtrToStructure(buf, typeof(RAWINPUTHEADER));
            if (h.dwType != 2) return; // RIM_TYPEHID
            string name = DeviceName(h.hDevice);
            int off = (int)hdr;
            int sizeHid = Marshal.ReadInt32(buf, off);
            int count = Marshal.ReadInt32(buf, off + 4);
            bool nonZero = false;
            string hex = "";
            for (int i = 0; i < sizeHid * count && off + 8 + i < size; i++)
            {
                byte b = Marshal.ReadByte(buf, off + 8 + i);
                hex += b.ToString("X2");
                if (i > 0 && b != 0) nonZero = true;   // byte 0 is report id
            }
            bool isHeadset = name.ToUpperInvariant().Contains(HEADSET_HW);
            Log("rawinput dev=" + name + " data=" + hex + " headset=" + isHeadset);
            if (isHeadset && nonZero) lastHeadsetTick = Environment.TickCount;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    static string DeviceName(IntPtr dev)
    {
        uint len = 0;
        GetRawInputDeviceInfo(dev, 0x20000007, IntPtr.Zero, ref len);
        if (len == 0) return "";
        IntPtr p = Marshal.AllocHGlobal((int)len * 2);
        try { GetRawInputDeviceInfo(dev, 0x20000007, p, ref len); return Marshal.PtrToStringUni(p) ?? ""; }
        finally { Marshal.FreeHGlobal(p); }
    }

    static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
            if (k.vkCode == VK_MEDIA_PLAY_PAUSE && k.dwExtraInfo != MAGIC)
            {
                DrainRawInput();
                long age = Environment.TickCount - lastHeadsetTick;
                bool down = (wParam == (IntPtr)0x100 || wParam == (IntPtr)0x104);
                Log("hook play/pause " + (down ? "down" : "up") + " flags=" + k.flags + " headsetAge=" + age);
                if (age >= 0 && age < 400)
                {
                    if (down && Environment.TickCount - lastToggleTick > 250)
                    {
                        lastToggleTick = Environment.TickCount;
                        PostMessage(win.Handle, 0x8001, IntPtr.Zero, IntPtr.Zero);
                    }
                    return (IntPtr)1; // swallow: don't play/pause
                }
            }
        }
        return CallNextHookEx(hook, nCode, wParam, lParam);
    }

    static void ToggleMute()
    {
        try
        {
            bool? state = Audio.ToggleMicMute(MIC_NAME_MATCH);
            Log("mic muted=" + state);
            if (state == true) { Console.Beep(500, 120); }
            else if (state == false) { Console.Beep(900, 80); Console.Beep(1200, 80); }
        }
        catch (Exception e) { Log("toggle error " + e); }
    }

    class MsgWindow : NativeWindow
    {
        public MsgWindow() { CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x00FF) HandleRawInput(m.LParam);
            if (m.Msg == 0x8001) ToggleMute();
            base.WndProc(ref m);
        }
    }

    // ---- Win32 ----
    delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }
    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTHEADER { public uint dwType, dwSize; public IntPtr hDevice, wParam; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, LowLevelKeyboardProc fn, IntPtr mod, uint tid);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] r, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint hdr);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr dev, uint cmd, IntPtr data, ref uint size);
    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}

// ---- Core Audio (mic endpoint mute) ----
static class Audio
{
    public static bool? ToggleMicMute(string match)
    {
        var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        IMMDeviceCollection col;
        en.EnumAudioEndpoints(1 /*eCapture*/, 1 /*ACTIVE*/, out col);
        uint n; col.GetCount(out n);
        for (uint i = 0; i < n; i++)
        {
            IMMDevice d; col.Item(i, out d);
            IPropertyStore ps; d.OpenPropertyStore(0, out ps);
            var key = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
            PROPVARIANT v; ps.GetValue(ref key, out v);
            string name = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "";
            if (name.ToUpperInvariant().Contains(match.ToUpperInvariant()))
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object o; d.Activate(ref iid, 23, IntPtr.Zero, out o);
                var vol = (IAudioEndpointVolume)o;
                bool m; vol.GetMute(out m);
                Guid ctx = Guid.Empty;
                vol.SetMute(!m, ref ctx);
                return !m;
            }
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection col);
        int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { int GetCount(out uint n); int Item(uint i, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        int OpenPropertyStore(int access, out IPropertyStore ps);
    }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        int GetCount(out uint c); int GetAt(uint i, out PROPERTYKEY k);
        int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr n); int UnregisterControlChangeNotify(IntPtr n);
        int GetChannelCount(out uint c);
        int SetMasterVolumeLevel(float l, ref Guid g); int SetMasterVolumeLevelScalar(float l, ref Guid g);
        int GetMasterVolumeLevel(out float l); int GetMasterVolumeLevelScalar(out float l);
        int SetChannelVolumeLevel(uint c, float l, ref Guid g); int SetChannelVolumeLevelScalar(uint c, float l, ref Guid g);
        int GetChannelVolumeLevel(uint c, out float l); int GetChannelVolumeLevelScalar(uint c, out float l);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
}
