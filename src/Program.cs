using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;

[assembly: System.Reflection.AssemblyTitle("Halo")]
[assembly: System.Reflection.AssemblyProduct("Halo")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Halo
{
    public static class Program
    {
        // Per user and per sign-in session, so two people on one PC never meet.
        static readonly string Id = "Halo-" + WindowsIdentity.GetCurrent().User.Value + "-" + Process.GetCurrentProcess().SessionId;

        [STAThread]
        public static int Main(string[] args)
        {
            Settings.Load();
            if (args.Length >= 3 && args[0] == "--convert") return Convert(args[1], args.Skip(2));
            string snapshot = null, stage = null;
#if SNAPSHOT
            if (args.Length >= 4 && args[0] == "--snapshot") { snapshot = args[1]; stage = args[2]; args = args.Skip(3).ToArray(); }
#endif
            var files = args.Select(Clean).Where(f => f != null).ToList();
            if (files.Count == 0) return 2;
            var cursor = Native.Cursor();
            // Remembers which code start-up needs and prepares it on a second core next time.
            System.Runtime.ProfileOptimization.SetProfileRoot(AppDomain.CurrentDomain.BaseDirectory);
            System.Runtime.ProfileOptimization.StartProfile("startup.cache");

            using (var mutex = new Mutex(false, @"Local\" + Id))
            {
                bool first = Own(mutex, 0);
                if (!first && files.All(Send)) return 0;
                if (!first) first = Own(mutex, 300); // the other ring closed while we were asking
                Show(files, cursor, first ? mutex : null, snapshot, stage);
            }
            return 0;
        }

        static bool Own(Mutex m, int ms)
        {
            try { return m.WaitOne(ms); }
            catch (AbandonedMutexException) { return true; }
        }

        static string Clean(string arg)
        {
            try
            {
                var p = Path.GetFullPath(arg.Trim('"'));
                if (Path.GetPathRoot(p).Equals(p, StringComparison.OrdinalIgnoreCase)) return null; // a whole drive
                p = p.TrimEnd('\\');
                return File.Exists(p) || Directory.Exists(p) ? p : null;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
        }

        static bool Send(string file)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", Id, PipeDirection.InOut))
                {
                    pipe.Connect(2500);
                    var b = Encoding.UTF8.GetBytes(file);
                    pipe.Write(BitConverter.GetBytes(b.Length), 0, 4);
                    pipe.Write(b, 0, b.Length);
                    pipe.Flush();
                    return pipe.ReadByte() == 1;
                }
            }
            catch (TimeoutException) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)] // keeps WPF from loading in the short-lived senders
        static void Show(List<string> files, Native.POINT cursor, Mutex mutex, string snapshot, string stage)
        {
            var locate = Locator.Begin(files[0]); // runs while the interface loads
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            Action release = delegate
            {
                if (mutex == null) return;
                mutex.ReleaseMutex();
                mutex = null;
            };
            Native.POINT center;
            bool onItem = locate(out center);
            var ring = new Ring(files, onItem ? center : cursor, onItem, release);
            if (mutex != null) new Thread(() => Listen(ring)) { IsBackground = true }.Start();
#if SNAPSHOT
            if (snapshot != null) ring.Loaded += (s, e) => ring.Snapshot(snapshot, stage);
#endif
            app.Run(ring);
            release();
        }

        static void Listen(Ring ring)
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            bool open = true;
            while (open)
            {
                try
                {
                    using (var pipe = new NamedPipeServerStream(Id, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, security))
                    {
                        pipe.WaitForConnection();
                        var r = new BinaryReader(pipe);
                        int n = r.ReadInt32();
                        if (n <= 0 || n > 200000) continue;
                        var file = Clean(Encoding.UTF8.GetString(r.ReadBytes(n)));
                        open = (bool)ring.Dispatcher.Invoke(new Func<bool>(() => file == null || ring.Add(file)));
                        pipe.WriteByte((byte)(open ? 1 : 0));
                        pipe.WaitForPipeDrain();
                    }
                }
                catch (IOException) { }
                catch (OperationCanceledException) { return; }
            }
        }

        /// <summary>Halo.exe --convert PNG file...  Same engine without the ring, for scripts and tests.</summary>
        static int Convert(string target, IEnumerable<string> args)
        {
            var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            Trace.Listeners.Add(new TextWriterTraceListener(output));
            var files = args.Select(Clean).Where(f => f != null).ToList();
            if (files.Count == 0) { output.WriteLine("ERROR no such file"); return 2; }
            foreach (var n in new[] { Formats.Smaller, Formats.Extract })
                if (n.Equals(target, StringComparison.OrdinalIgnoreCase)) target = n;
            if (target != Formats.Smaller && target != Formats.Extract) target = target.ToUpperInvariant();
            var result = new Engine(CancellationToken.None, delegate { }).Run(files, target);
            foreach (var s in result.Saved) output.WriteLine("SAVED " + s);
            foreach (var e in result.Errors) output.WriteLine("ERROR " + e);
            return result.Errors.Count == 0 ? 0 : 1;
        }
    }
}
