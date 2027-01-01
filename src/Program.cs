using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("StudyShelf")]
[assembly: System.Reflection.AssemblyProduct("StudyShelf")]
[assembly: System.Reflection.AssemblyCompany("StudyShelf")]
[assembly: System.Reflection.AssemblyDescription("Light PDF reader that organises school files into subject tabs")]
[assembly: System.Reflection.AssemblyVersion("3.5.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.5.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("3.5")]

namespace StudyShelf
{
    static class Program
    {
        /// <summary>Set before closing to start again (used when the language changes).</summary>
        public static bool Reopen;

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint mode);

        [STAThread]
        static void Main(string[] args)
        {
            bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
            if (win)
            {
                try { SetProcessDPIAware(); } catch { }
                // no Windows error pop-ups from helper programs (e.g. the converter): failures are handled in the app
                try { SetErrorMode(0x0001 | 0x0002 | 0x8000); } catch { }
            }

            // Only one window: a second launch (e.g. double-clicking a PDF) hands its files to the running app.
            bool first = true;
            Mutex mutex = null;
            if (win) mutex = new Mutex(true, "StudyShelf-single-" + Environment.UserName, out first);
            else if (!Os.TakeLock(args.Select(a => { try { return Path.GetFullPath(a); } catch { return a; } }).ToArray())) return;
            if (!first)
            {
                try
                {
                    if (win) { try { AllowSetForegroundWindow(-1); } catch { } }
                    using (var c = new NamedPipeClientStream(".", MainForm.PipeName, PipeDirection.Out))
                    {
                        c.Connect(2000);
                        using (var w = new StreamWriter(c))
                            w.Write(string.Join("\n", args.Select(a => { try { return Path.GetFullPath(a); } catch { return a; } })) + "\n");
                    }
                    return;
                }
                catch { /* the other copy isn't answering: just start normally */ }
            }

            if (win)
            {
                string dll = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "pdfium.dll");
                if (!File.Exists(dll))
                {
                    MessageBox.Show("pdfium.dll is missing.\nPlease reinstall StudyShelf.", "StudyShelf", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (o, e) =>
            {
                string where = string.Join("\n", (e.Exception.StackTrace ?? "").Split('\n').Take(6).Select(l => l.Trim()));
                MessageBox.Show(e.Exception.Message + "\n\n" + where + "\n\n" + L.T("(Press Ctrl+C to copy this message.)"),
                    "StudyShelf \u2013 " + L.T("something went wrong"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            try { Pdfium.Init(); }
            catch (Exception ex)
            {
                MessageBox.Show("Couldn't load the PDF engine (pdfium):\n" + ex.Message + (win ? "\n\nStudyShelf needs 64-bit Windows." : ""), "StudyShelf", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Application.Run(new MainForm(args));
            if (Reopen)
            {
                // let the new copy be the "first" one
                if (win) mutex.Close(); else Os.ReleaseLock();
                try
                {
                    if (win) System.Diagnostics.Process.Start(Application.ExecutablePath);
                    else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Os.Which("mono") ?? "mono", Os.Args(Application.ExecutablePath)) { UseShellExecute = false });
                }
                catch { }
            }
            Os.ReleaseLock();
            if (!win) Os.Quit(0); // everything is saved; Mono would wait several seconds for a thread that listens to X11
            GC.KeepAlive(mutex);
        }
    }
}
