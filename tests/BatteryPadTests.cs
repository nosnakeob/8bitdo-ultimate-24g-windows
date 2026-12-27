using System;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;

class MapperValidation
{
    static void Check(bool ok)
    {
        if (!ok)
            throw new Exception("Bad mapping");
    }

    static void TestFeedback()
    {
        var report = new System.Collections.Concurrent.BlockingCollection<string>();
        using (var r = new Rumble(p =>
        {
            report.Add(BitConverter.ToString(p));
            return true;
        }, null, null))
        {
            string got;
            foreach (var pair in new int[]
            {
                140,
                190 << 8,
                0xffff,
                0,
                1,
                0x8000
            }

            )
            {
                r.OnFeedback(null, new Nefarius.ViGEm.Client.Targets.Xbox360.Xbox360FeedbackReceivedEventArgs((byte)(pair & 255), (byte)(pair >> 8), 3));
                Check(report.TryTake(out got, 1000) && got == String.Format("A5-DB-{0:X2}-{1:X2}", pair & 255, pair >> 8));
            }

            Console.WriteLine("ViGEm large/small/combined/stop and 8-bit boundaries OK");
        }

        string final;
        Check(report.TryTake(out final, 1000) && final == "A5-DB-00-00");
        Console.WriteLine("Rumble shutdown OK");
    }

    static void Main()
    {
        TestFeedback();
        var level = new Meter.Filter();
        var frame = new byte[11];
        frame[0] = 3;
        foreach (byte n in new byte[]
        {
            52,
            53,
            51,
            52,
            99,
            255
        }

        )
        {
            frame[10] = n;
            level.Observe(frame);
        }

        Check(level.Level == 52);
        Check(Bridge.IsTarget(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&00022dc8_PID&3012#TEST-PAD#{4d1e55b2-f16f-11cf-88cb-001111000030}"));
        Check(!Bridge.IsTarget(@"\\?\HID#VID_2DC8&PID_3012"));
        var pipe = "PadTest" + Guid.NewGuid().ToString("N");
        using (var server = new System.IO.Pipes.NamedPipeServerStream(pipe, System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous))
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset))
        {
            var wait = server.BeginWaitForConnection(null, null);
            using (var file = Bridge.CreateFile(@"\\.\pipe\" + pipe, 0xC0000000, 0, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero))
            {
                if (file.IsInvalid || !wait.AsyncWaitHandle.WaitOne(1500))
                {
                    Console.WriteLine("pipe failed " + Marshal.GetLastWin32Error());
                    Environment.Exit(1);
                }

                server.EndWaitForConnection(wait);
                using (var read = new Bridge.Reader(file, stop))
                {
                    PadState st;
                    byte[] q =
                    {
                        3,
                        15,
                        127,
                        127,
                        127,
                        127,
                        0,
                        0,
                        1,
                        0,
                        54
                    };
                    Console.WriteLine("waiting for press");
                    var writer = new Thread(new ThreadStart(delegate
                    {
                        Thread.Sleep(20);
                        server.Write(q, 0, q.Length);
                    }));
                    writer.Start();
                    Check(read.Next(out st, 1500) && st.bits == 4096);
                    writer.Join();
                    Console.WriteLine("waiting release");
                    q[8] = 0;
                    var write = server.BeginWrite(q, 0, q.Length, null, null);
                    Check(read.Next(out st, 1000) && st.bits == 0);
                    server.EndWrite(write);
                    Console.WriteLine("checking timeout");
                    Check(!read.Next(out st, 25));
                    stop.Set();
                    Check(!read.Next(out st, 500));
                    Console.WriteLine("overlapped read, button press/release, timeout and cancel OK");
                }
            }
        }

        var r = new byte[]
        {
            3,
            15,
            127,
            127,
            127,
            127,
            0,
            0,
            0,
            0,
            55
        };
        var p = PadState.Parse(r);
        Check(p.bits == 0 && p.lx == 0 && p.ly == 0 && p.rx == 0 && p.ry == 0);
        int[] buttons =
        {
            4096,
            8192,
            0,
            16384,
            32768,
            0,
            256,
            512,
            0,
            0,
            32,
            16,
            1024,
            64,
            128,
            0
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            r[8] = (byte)(1 << i);
            r[9] = (byte)((1 << i) >> 8);
            Check(PadState.Parse(r).bits == buttons[i]);
        }

        r[8] = r[9] = 0;
        int[] hats =
        {
            1,
            9,
            8,
            10,
            2,
            6,
            4,
            5
        };
        for (int i = 0; i < 8; i++)
        {
            r[1] = (byte)i;
            Check(PadState.Parse(r).bits == hats[i]);
        }

        r[2] = r[5] = 0;
        r[3] = r[4] = 255;
        r[6] = 42;
        r[7] = 190;
        p = PadState.Parse(r);
        Check(p.lx < -32000 && p.ly < -32000 && p.rx > 32000 && p.ry > 32000 && p.rt == 42 && p.lt == 190);
        byte[] idle =
        {
            3,
            15,
            127,
            127,
            127,
            127,
            0,
            0,
            0,
            0,
            54
        };
        var prev = new PadState();
        int changed = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 1000000; i++)
        {
            idle[10] = (byte)(53 + (i & 1));
            idle[8] = (byte)((i % 1000 == 3) ? 1 : 0);
            var next = PadState.Parse(idle);
            if (next.Same(prev))
                continue;
            changed++;
            prev = next;
        }

        watch.Stop();
        Check(changed == 2000);
        Console.WriteLine("parse+filter 1M packets {0} ms, {1} state changes", watch.Elapsed.TotalMilliseconds, changed);
        Console.WriteLine("Offline neutral/buttons/hat/axes/triggers OK");
    }
}
