using System;
using System.IO;

namespace ShortcutHookCore.Runtime;

public static class ShortcutHookPaths
{
    public static string UserDataRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShortcutHook");

    public static string ProgramRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ShortcutHook");
}
