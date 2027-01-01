using System.Windows;
using System.IO;
using System;

namespace ShortcutHookUI;

public partial class App : Application
{
    public App()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && string.Equals(args[1], "--extract-daemon", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (args.Length != 3)
                    throw new ArgumentException("Expected a target path for the embedded daemon.");
                InstallService.ExtractEmbeddedDaemon(args[2]);
            }
            catch (Exception ex)
            {
                Environment.ExitCode = 1;
                try
                {
                    Directory.CreateDirectory(InstallService.ScriptRoot);
                    File.AppendAllText(
                        Path.Combine(InstallService.ScriptRoot, "ShortcutHook.log"),
                        $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  Daemon extraction failed: {ex}{Environment.NewLine}");
                }
                catch { }
            }
            Environment.Exit(Environment.ExitCode);
        }

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            File.WriteAllText(@"D:\Projects\ShortcutHook\crash.log", e.ExceptionObject.ToString());
        };
        this.DispatcherUnhandledException += (s, e) =>
        {
            File.WriteAllText(@"D:\Projects\ShortcutHook\crash.log", e.Exception.ToString());
            e.Handled = true;
        };
    }
}
