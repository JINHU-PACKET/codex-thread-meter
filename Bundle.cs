using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex Thread Meter")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]

partial class Meter
{
    const string Hash = "B39B944B9D5B7C7A4C1F4B6FC08577572D107E2373DB89A087D2F331944BC4F8";
    static bool Verified(string path)
    {
        if (!File.Exists(path)) return false;
        using (var file = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") == Hash;
    }

    // ccusage runs as a normal process. Extract only the pinned, verified payload.
    static string PrepareCli()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CodexThreadMeter", "bin", "20.1.4");
        Directory.CreateDirectory(dir);
        var cli = Path.Combine(dir, "ccusage.exe");
        var assembly = Assembly.GetExecutingAssembly();
        var license = Path.Combine(dir, "CCUSAGE-LICENSE.txt");
        if (!File.Exists(license))
            using (var input = assembly.GetManifestResourceStream("ccusage.license"))
            using (var output = File.Open(license, FileMode.CreateNew, FileAccess.Write))
                input.CopyTo(output);
        if (Verified(cli)) return cli;
        var temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var input = assembly.GetManifestResourceStream("ccusage.native"))
            using (var output = File.Open(temp, FileMode.CreateNew, FileAccess.Write))
                input.CopyTo(output);
            if (!Verified(temp)) throw new InvalidDataException("ccusage SHA-256 mismatch");
            if (File.Exists(cli)) File.Replace(temp, cli, null);
            else File.Move(temp, cli);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return cli;
    }

    static bool Own(Mutex gate, int timeout)
    {
        try { return gate.WaitOne(timeout); }
        catch (AbandonedMutexException) { return true; }
    }

    static void Launch()
    {
        using (var gate = new Mutex(false, @"Local\CodexThreadMeter"))
        using (showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CodexThreadMeterShow"))
        using (var ack = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CodexThreadMeterShown"))
        {
            if (!Own(gate, 0))
            {
                ack.Reset();
                showRequest.Set();
                // If the old window is closing, wait for ownership instead of dropping the launch.
                int result;
                try { result = WaitHandle.WaitAny(new WaitHandle[] { ack, gate }, 5000); }
                catch (AbandonedMutexException) { result = 1; }
                if (result == 0) return;
                if (result != 1) throw new TimeoutException(zh ? "已有悬浮窗未响应，请从托盘退出旧版再启动。" : "Exit the previous meter from the tray and retry.");
            }
            try
            {
                showRequest.Reset();
                shownAck = ack;
                exe = PrepareCli();
                LoadPlan();
                Application.Run(new Meter());
            }
            finally { gate.ReleaseMutex(); }
        }
    }
    static EventWaitHandle shownAck;
}
