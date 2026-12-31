using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ipega {
    enum OutputMode { Monitor, Xbox, KeyboardMouse }

    sealed class Router : IDisposable {
        readonly Device device = new Device();
        readonly Thread worker;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly object snapshotLock = new object();
        readonly DesktopOutput desktop = new DesktopOutput();
        volatile OutputMode mode;
        Reading latest = Reading.Neutral();
        int slot = -1;
        double meanMs, worstMs;
        string error;

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);

        public Router() {
            worker = new Thread(Run) { IsBackground = true, Name = "iPega input and output" };
            worker.Start();
        }

        public void SetMode(OutputMode value) {
            lock (snapshotLock) { error = null; mode = value; }
        }

        public int Snapshot(out Reading reading, out double interval, out double peak, out string fault) {
            lock (snapshotLock) {
                reading = latest;
                interval = meanMs;
                peak = worstMs;
                fault = error;
                return slot;
            }
        }

        void Run() {
            bool precise = timeBeginPeriod(1) == 0;
            XboxOutput xbox = null;
            OutputMode previousMode = OutputMode.Monitor;
            Reading lastSent = Reading.Neutral();
            bool sent = false;
            long lastTick = 0;
            try {
                while (!stop.WaitOne(0)) {
                    long now = Stopwatch.GetTimestamp();
                    double elapsed = lastTick == 0 ? 0.004 : (now - lastTick) / (double)Stopwatch.Frequency;
                    lastTick = now;
                    if (device.Slot < 0) device.Slot = device.Find();
                    Reading report;
                    bool connected = device.Read(out report);
                    OutputMode requested = mode;
                    try {
                        if (!connected || requested != previousMode) {
                            desktop.Release();
                            if (xbox != null) { xbox.Dispose(); xbox = null; }
                            sent = false;
                        }
                        previousMode = requested;
                        if (connected && requested == OutputMode.Xbox) {
                            if (xbox == null) xbox = new XboxOutput();
                            if (!sent || !lastSent.Same(report)) {
                                xbox.Submit(XboxReport.FromReading(report));
                                lastSent = report;
                                sent = true;
                            }
                        }
                        if (connected && requested == OutputMode.KeyboardMouse)
                            desktop.Submit(report, Math.Min(elapsed, 0.025));
                    } catch (Exception ex) {
                        lock (snapshotLock) { error = ex.Message; mode = OutputMode.Monitor; }
                    }
                    lock (snapshotLock) {
                        slot = connected ? device.Slot : -1;
                        latest = report;
                        if (connected && elapsed < 0.1) {
                            meanMs = meanMs == 0 ? elapsed * 1000 : meanMs * 0.98 + elapsed * 20;
                            worstMs = Math.Max(worstMs, elapsed * 1000);
                        } else if (!connected) {
                            meanMs = worstMs = 0;
                        }
                    }
                    if (!connected) device.Slot = -1;
                    stop.WaitOne(connected ? 4 : 200);
                }
            } finally {
                desktop.Release();
                if (xbox != null) xbox.Dispose();
                if (precise) timeEndPeriod(1);
            }
        }

        public void Dispose() {
            stop.Set();
            worker.Join();
            stop.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct XboxReport {
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;

        static readonly ushort[] ButtonMap = {
            0x1000, 0x2000, 0, 0x4000, 0x8000, 0, 0x0100, 0x0200,
            0, 0, 0x0020, 0x0010, 0, 0x0040, 0x0080
        };
        static readonly ushort[] HatMap = { 1, 9, 8, 10, 2, 6, 4, 5 };

        static short Axis(uint raw, bool invert) {
            int centered = (int)Math.Min(raw, 65535u) - 32768;
            if (Math.Abs(centered) <= 1) return 0;
            return (short)(invert ? Math.Min(32767, -centered) : centered);
        }

        public static XboxReport FromReading(Reading value) {
            ushort buttons = value.Hat < 0 ? (ushort)0 : HatMap[value.Hat];
            for (int i = 0; i < ButtonMap.Length; i++)
                if ((value.buttons & (1u << i)) != 0) buttons |= ButtonMap[i];
            return new XboxReport {
                Buttons = buttons,
                LeftTrigger = (byte)((value.buttons & (1u << 8)) != 0 ? 255 : 0),
                RightTrigger = (byte)((value.buttons & (1u << 9)) != 0 ? 255 : 0),
                LeftX = Axis(value.x, false), LeftY = Axis(value.y, true),
                RightX = Axis(value.z, false), RightY = Axis(value.r, true)
            };
        }
    }

    sealed class XboxOutput : IDisposable {
        const string Library = "ViGEmClient.dll";
        const uint Success = 0x20000000;
        IntPtr client, target;
        bool attached;

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr vigem_alloc();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern void vigem_free(IntPtr client);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern uint vigem_connect(IntPtr client);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern void vigem_disconnect(IntPtr client);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr vigem_target_x360_alloc();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern void vigem_target_free(IntPtr target);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern uint vigem_target_add(IntPtr client, IntPtr target);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern uint vigem_target_remove(IntPtr client, IntPtr target);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern uint vigem_target_x360_update(IntPtr client, IntPtr target, XboxReport report);

        public XboxOutput() {
            try {
                client = vigem_alloc();
                if (client == IntPtr.Zero) throw new InvalidOperationException("Could not allocate the ViGEm client.");
                Check(vigem_connect(client), "Connect to ViGEmBus");
                target = vigem_target_x360_alloc();
                if (target == IntPtr.Zero) throw new InvalidOperationException("Could not allocate the Xbox target.");
                Check(vigem_target_add(client, target), "Create virtual Xbox pad");
                attached = true;
            } catch {
                Dispose();
                throw;
            }
        }

        static void Check(uint result, string action) {
            if (result != Success)
                throw new InvalidOperationException(String.Format("{0} failed (0x{1:X8}).", action, result));
        }

        public void Submit(XboxReport report) { Check(vigem_target_x360_update(client, target, report), "Send Xbox report"); }

        public void Dispose() {
            if (attached) {
                vigem_target_x360_update(client, target, new XboxReport());
                vigem_target_remove(client, target);
                attached = false;
            }
            if (target != IntPtr.Zero) { vigem_target_free(target); target = IntPtr.Zero; }
            if (client != IntPtr.Zero) { vigem_disconnect(client); vigem_free(client); client = IntPtr.Zero; }
        }
    }

    sealed class DesktopOutput {
        // Physical scan codes for W, A, S, D.
        static readonly ushort[] ScanCodes = { 0x11, 0x1e, 0x1f, 0x20 };
        readonly Input[] buffer = new Input[1];
        int held;
        double carryX, carryY;

        [StructLayout(LayoutKind.Sequential)]
        struct Mouse { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)]
        struct Payload {
            [FieldOffset(0)] public Mouse Mouse;
            [FieldOffset(0)] public Keyboard Keyboard;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Input { public uint Kind; public Payload Payload; }
        static readonly int InputSize = Marshal.SizeOf(typeof(Input));
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint count, Input[] input, int size);

        static int Direction(int desired, int held, int bit, double value) {
            return value >= ((held & bit) != 0 ? 0.35 : 0.50) ? desired | bit : desired;
        }

        internal static int Wasd(Reading report, int held) {
            double x = Reading.Unit(report.x), y = Reading.Unit(report.y);
            int result = Direction(0, held, 1, -y);
            result = Direction(result, held, 2, -x);
            result = Direction(result, held, 4, y);
            return Direction(result, held, 8, x);
        }

        public void Submit(Reading report, double elapsed) {
            SetKeys(Wasd(report, held));
            double x = Reading.Unit(report.z), y = Reading.Unit(report.r);
            double length = Math.Sqrt(x * x + y * y);
            if (length <= 0.16) { carryX = carryY = 0; return; }
            double speed = 1250 * Math.Pow(Math.Min(1, (length - 0.16) / 0.84), 1.6);
            carryX += x / length * speed * elapsed;
            carryY += y / length * speed * elapsed;
            int dx = (int)carryX, dy = (int)carryY;
            if (dx == 0 && dy == 0) return;
            carryX -= dx; carryY -= dy;
            buffer[0] = new Input { Payload = new Payload { Mouse = new Mouse { X = dx, Y = dy, Flags = 1 } } };
            SendInput(1, buffer, InputSize);
        }

        void SetKeys(int desired) {
            for (int i = 0; i < ScanCodes.Length; i++) {
                int bit = 1 << i;
                if (((held ^ desired) & bit) == 0) continue;
                bool down = (desired & bit) != 0;
                buffer[0] = new Input { Kind = 1, Payload = new Payload {
                    Keyboard = new Keyboard { Scan = ScanCodes[i], Flags = down ? 8u : 10u }
                } };
                if (SendInput(1, buffer, InputSize) == 1) held ^= bit;
            }
        }

        public void Release() { SetKeys(0); carryX = carryY = 0; }
    }
}
