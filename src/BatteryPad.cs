// 8BitDo Ultimate 2.4G, FW 2.04, classic Bluetooth. No edits to the controller or game.
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using System;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

struct PadState
{
    public ushort bits;
    public short lx, ly, rx, ry;
    public byte lt, rt;
    static readonly ushort[] hats =
    {
        1,
        9,
        8,
        10,
        2,
        6,
        4,
        5,
        0,
        0,
        0,
        0,
        0,
        0,
        0,
        0
    };
    static short axis(int n, bool flip)
    {
        int x = n - 127;
        if (x >= -2 && x <= 2)
            return 0;
        return (short)Math.Max(-32768, Math.Min(32767, (flip ? -x : x) * 258));
    }

    public static PadState Parse(byte[] r)
    {
        if (r.Length != 11 || r[0] != 3)
            throw new InvalidDataException();
        var p = new PadState();
        int a = r[8], b = r[9];
        p.bits = (ushort)(hats[r[1] & 15] | ((a & 3) << 12) | ((a & 24) << 11) | ((a & 192) << 2) | ((b & 4) << 3) | ((b & 8) << 1) | ((b & 96) << 1) | ((b & 16) << 6));
        p.lx = axis(r[2], false);
        p.ly = axis(r[3], true);
        p.rx = axis(r[4], false);
        p.ry = axis(r[5], true);
        p.lt = r[7];
        p.rt = r[6];
        return p;
    }

    public bool Same(PadState b)
    {
        return bits == b.bits && lx == b.lx && ly == b.ly && rx == b.rx && ry == b.ry && lt == b.lt && rt == b.rt;
    }

    public void Send(IXbox360Controller pad)
    {
        pad.SetButtonsFull(bits);
        pad.SetAxisValue(Xbox360Axis.LeftThumbX, lx);
        pad.SetAxisValue(Xbox360Axis.LeftThumbY, ly);
        pad.SetAxisValue(Xbox360Axis.RightThumbX, rx);
        pad.SetAxisValue(Xbox360Axis.RightThumbY, ry);
        pad.SetSliderValue(Xbox360Slider.LeftTrigger, lt);
        pad.SetSliderValue(Xbox360Slider.RightTrigger, rt);
        pad.SubmitReport();
    }
}

// 8BitDo Ultimate 2.4G, Bluetooth D-mode, FW 2.04.
// Protocol confirmed by Moonlight TCL PR #5. A5 is the report ID, not payload following ID 05.
sealed class Rumble : IDisposable
{
    [DllImport("hid.dll")]
    static extern bool HidD_GetPreparsedData(SafeFileHandle f, out IntPtr p);
    [DllImport("hid.dll")]
    static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")]
    static extern int HidP_GetCaps(IntPtr p, [Out] ushort[] data);
    [DllImport("hid.dll")]
    static extern int HidP_GetValueCaps(int type, [Out] byte[] caps, ref ushort count, IntPtr p);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle f, byte[] data, int len, out int size, IntPtr ov);
    internal static bool Supported(SafeFileHandle input)
    {
        IntPtr p;
        if (!HidD_GetPreparsedData(input, out p))
            return false;
        try
        {
            var caps = new ushort[32];
            var value = new byte[72];
            ushort count = 1;
            return HidP_GetCaps(p, caps) == 0x110000 && caps[0] == 5 && caps[1] == 1 && caps[2] == 11 && caps[3] == 4 && HidP_GetValueCaps(1, value, ref count, p) == 0x110000 && count == 1 && value[2] == 0xA5 && BitConverter.ToUInt16(value, 0) == 15 && BitConverter.ToUInt16(value, 56) == 0x70 && BitConverter.ToUInt16(value, 18) == 8 && BitConverter.ToUInt16(value, 20) == 3;
        }
        finally
        {
            HidD_FreePreparsedData(p);
        }
    }

    static bool Output(SafeFileHandle f, byte[] packet)
    {
        int n;
        return WriteFile(f, packet, 4, out n, IntPtr.Zero) && n == 4;
    }

    internal static Rumble Attach(string path, SafeFileHandle input, IXbox360Controller pad)
    {
        if (!Bridge.IsTarget(path) || !Supported(input))
            return null;
        var f = Bridge.CreateFile(path, 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (f.IsInvalid)
        {
            f.Dispose();
            return null;
        }

        var feedback = new Rumble(packet => Output(f, packet), f, pad);
        return feedback;
    }

    readonly object sync = new object ();
    readonly Thread worker;
    readonly IXbox360Controller controller;
    readonly Func<byte[], bool> send;
    readonly IDisposable handle;
    bool closed, dirty;
    int desired;
    internal Rumble(Func<byte[], bool> output, IDisposable resource, IXbox360Controller pad)
    {
        send = output;
        handle = resource;
        controller = pad;
        worker = new Thread(WriteLoop)
        {
            IsBackground = true,
            Name = "8BitDo motor output"
        };
        worker.Start();
        if (controller != null)
            controller.FeedbackReceived += OnFeedback;
    }

    internal void OnFeedback(object sender, Xbox360FeedbackReceivedEventArgs e)
    {
        lock (sync)
        {
            if (closed)
                return;
            desired = (int)e.LargeMotor | ((int)e.SmallMotor << 8);
            dirty = true;
            Monitor.Pulse(sync);
        }
    }

    void WriteLoop()
    {
        var report = new byte[]
        {
            0xA5,
            0xDB,
            0,
            0
        };
        int previous = 0;
        try
        {
            while (true)
            {
                int value;
                lock (sync)
                {
                    // A missing STOP from a crashed game must not leave the motors running indefinitely.
                    if (!closed && !dirty)
                        Monitor.Wait(sync, previous != 0 ? 8000 : Timeout.Infinite);
                    if (closed)
                        break;
                    value = dirty ? desired : 0;
                    dirty = false;
                }

                if (value == previous)
                    continue;
                report[2] = (byte)(value & 255);
                report[3] = (byte)(value >> 8);
                if (!send(report))
                    break;
                previous = value;
            }
        }
        catch (IOException)
        {
        }
        finally
        {
            report[2] = report[3] = 0;
            try
            {
                send(report);
            }
            catch (IOException)
            {
            }

            if (handle != null)
                handle.Dispose();
        }
    }

    public void Dispose()
    {
        if (controller != null)
            controller.FeedbackReceived -= OnFeedback;
        lock (sync)
        {
            closed = true;
            Monitor.Pulse(sync);
        }

        worker.Join(300);
    }
}

class Bridge
{
    const string StopName = @"Local\BatteryPad.Ultimate24G.Stop";
    const string Instance = @"Local\EightBitDoBluetoothTest";
    static readonly Guid HidClass = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_List_SizeW(out int n, ref Guid g, string id, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_ListW(ref Guid g, string id, IntPtr buf, int len, int flags);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern SafeFileHandle CreateFile(string path, uint access, int share, IntPtr security, int disp, uint flags, IntPtr template);
    [DllImport("xinput1_4.dll")]
    static extern int XInputGetState(int user, [Out] byte[] data);
    [DllImport("hid.dll")]
    static extern bool HidD_GetAttributes(SafeFileHandle f, [In, Out] byte[] attrs);
    [DllImport("hid.dll")]
    static extern bool HidD_SetNumInputBuffers(SafeFileHandle f, int count);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle f, IntPtr data, int len, out int size, IntPtr overlapped);
    [DllImport("kernel32.dll")]
    static extern bool CancelIoEx(SafeFileHandle f, IntPtr overlapped);
    [DllImport("kernel32.dll")]
    static extern bool GetOverlappedResult(SafeFileHandle f, IntPtr overlapped, out int size, bool wait);
    internal static bool IsTarget(string path)
    {
        return path.StartsWith(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&00022dc8_pid&3012#", StringComparison.OrdinalIgnoreCase);
    }

    static string Find()
    {
        int n;
        Guid g = HidClass;
        if (CM_Get_Device_Interface_List_SizeW(out n, ref g, null, 0) != 0 || n <= 1 || n > 1048576)
            return null;
        IntPtr list = Marshal.AllocHGlobal(n * 2);
        try
        {
            if (CM_Get_Device_Interface_ListW(ref g, null, list, n, 0) != 0)
                return null;
            string selected = null;
            foreach (string path in Marshal.PtrToStringUni(list, n).Split('\0'))
            {
                if (!IsTarget(path))
                    continue;
                if (selected != null)
                    return null;
                selected = path;
            }

            return selected;
        }
        finally
        {
            Marshal.FreeHGlobal(list);
        }
    }

    static bool SlotFree()
    {
        byte[] state = new byte[16];
        for (int i = 0; i < 4; i++)
            if (XInputGetState(i, state) == 0)
                return false;
        return true;
    }

    // One pending read. Reuse the same packet, event and OVERLAPPED storage.
    internal sealed class Reader : IDisposable
    {
        readonly SafeFileHandle file;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        readonly WaitHandle[] events;
        readonly IntPtr packet = Marshal.AllocHGlobal(11);
        readonly IntPtr ov = Marshal.AllocHGlobal(32); // x64
        readonly byte[] buf = new byte[11];
        readonly Meter.Filter battery = new Meter.Filter();
        public Reader(SafeFileHandle f, EventWaitHandle stop)
        {
            file = f;
            events = new WaitHandle[]
            {
                stop,
                ready
            };
        }

        public bool Next(out PadState state, int timeout)
        {
            state = new PadState();
            int size;
            ready.Reset();
            for (int i = 0; i < 24; i += 8)
                Marshal.WriteInt64(ov, i, 0);
            Marshal.WriteIntPtr(ov, 24, ready.SafeWaitHandle.DangerousGetHandle());
            if (!ReadFile(file, packet, 11, out size, ov))
            {
                if (Marshal.GetLastWin32Error() != 997)
                    return false;
                if (WaitHandle.WaitAny(events, timeout) != 1)
                {
                    CancelIoEx(file, ov);
                    GetOverlappedResult(file, ov, out size, true);
                    return false;
                }

                if (!GetOverlappedResult(file, ov, out size, false))
                    return false;
            }

            if (size != 11 || Marshal.ReadByte(packet) != 3)
                return false;
            Marshal.Copy(packet, buf, 0, 11);
            battery.Observe(buf);
            Meter.Percent = battery.Level;
            state = PadState.Parse(buf);
            return true;
        }

        public void Dispose()
        {
            Marshal.FreeHGlobal(packet);
            Marshal.FreeHGlobal(ov);
            ready.Dispose();
        }
    }

    static void Connect(string path, EventWaitHandle stop)
    {
        using (var file = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero))
        {
            byte[] id = new byte[12];
            id[0] = 12;
            if (file.IsInvalid || !HidD_GetAttributes(file, id) || BitConverter.ToUInt16(id, 4) != 0x2dc8 || BitConverter.ToUInt16(id, 6) != 0x3012)
                return;
            HidD_SetNumInputBuffers(file, 2); // bound stale inputs on this handle only
            using (var reader = new Reader(file, stop))
            {
                PadState state, previous = new PadState();
                if (!reader.Next(out state, 750) || !SlotFree() || stop.WaitOne(0))
                    return;
                using (var client = new ViGEmClient())
                {
                    var pad = client.CreateXbox360Controller();
                    pad.AutoSubmitReport = false;
                    pad.Connect();
                    try
                    {
                        // Only during device enumeration. Force a changed report before resetting ViGEm.
                        if (stop.WaitOne(350))
                            return;
                        pad.SetAxisValue(Xbox360Axis.LeftThumbX, 1);
                        pad.SubmitReport();
                        stop.WaitOne(12);
                        pad.ResetReport();
                        pad.SubmitReport();
                        if (stop.WaitOne(60))
                            return;
                        var check = new byte[16];
                        if (XInputGetState(0, check) != 0 || Array.FindIndex(check, 4, b => b != 0) >= 0)
                            return;
                        using (var rumble = Rumble.Attach(path, file, pad))
                        {
                            Meter.Status = rumble == null ? "Xbox | input only" : "Xbox | rumble";
                            while (!stop.WaitOne(0) && reader.Next(out state, 500))
                            {
                                if (state.Same(previous))
                                    continue;
                                state.Send(pad);
                                previous = state;
                            }
                        }
                    }
                    finally
                    {
                        try
                        {
                            pad.ResetReport();
                            pad.SubmitReport();
                        }
                        finally
                        {
                            pad.Disconnect();
                        }
                    }
                }
            }
        }
    }

    // Read-only. Includes host scheduling and idle reports, not button-to-screen latency.
    static int Timing()
    {
        var path = Find();
        if (path == null)
        {
            Console.WriteLine("Connect exactly one supported Bluetooth controller.");
            return 2;
        }

        using (var file = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero))
        using (var cancel = new ManualResetEvent(false))
        {
            if (file.IsInvalid)
                return 3;
            using (var reader = new Reader(file, cancel))
            {
                var gaps = new System.Collections.Generic.List<double>();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double last = -1;
                int changes = 0;
                PadState sample, previous = new PadState();
                while (clock.ElapsedMilliseconds < 10000 && reader.Next(out sample, 1000))
                {
                    double now = clock.Elapsed.TotalMilliseconds;
                    if (last >= 0)
                    {
                        gaps.Add(now - last);
                        if (!previous.Same(sample))
                            changes++;
                    }

                    last = now;
                    previous = sample;
                }

                if (gaps.Count == 0)
                    return 4;
                gaps.Sort();
                Console.WriteLine("HID gaps (ms)  median {0:F2}  p95 {1:F2}  max {2:F2}  intervals {3}  state changes {4}", gaps[gaps.Count / 2], gaps[(gaps.Count - 1) * 95 / 100], gaps[gaps.Count - 1], gaps.Count, changes);
                return 0;
            }
        }
    }

    static int RunBridge(EventWaitHandle stop)
    {
        do
        {
            try
            {
                string path = Find();
                Meter.Status = path == null ? "Waiting for Bluetooth" : "XInput busy";
                if (path != null && SlotFree())
                    Connect(path, stop);
            }
            catch (Exception e)
            {
                Meter.Status = "Check driver and bridge-error.log";
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bridge-error.log"), DateTime.Now.ToString("s") + " " + e.GetType().Name + ": " + e.Message);
                }
                catch
                {
                }

                if (stop.WaitOne(8000))
                    break;
            }
            finally
            {
                Meter.Percent = -1;
            }
        }
        while (!stop.WaitOne(2000));
        return 0;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--timing")
            return Timing();
        if (args.Length == 1 && args[0] == "--stop")
        {
            EventWaitHandle existing;
            if (EventWaitHandle.TryOpenExisting(StopName, out existing))
                using (existing)
                {
                    existing.Set();
                }

            return 0;
        }

        if (args.Length == 1 && args[0] == "--probe")
        {
            var target = Find();
            bool supports = false;
            if (target != null)
                using (var h = CreateFile(target, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    supports = !h.IsInvalid && Rumble.Supported(h);
                }

            Console.WriteLine("Bluetooth HID: " + (target != null) + " XInput free: " + SlotFree() + " Rumble format: " + supports);
            return 0;
        }

        bool hidden = args.Length == 1 && args[0] == "--no-tray";
        if (args.Length != 0 && !hidden)
            return 2;
        bool fresh;
        using (var owner = new Mutex(true, Instance, out fresh))
        {
            if (!fresh)
                return 0;
            using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName))
            {
                if (hidden)
                    return RunBridge(stop);
                var thread = new Thread(new ThreadStart(delegate
                {
                    RunBridge(stop);
                }));
                thread.IsBackground = true;
                thread.Start();
                Meter.Show(stop, thread);
                thread.Join(2000);
            }
        }

        return 0;
    }
}
