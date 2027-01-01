using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ShortcutHookCore.Runtime;

namespace ShortcutHook.Tests;

[TestClass]
public class ShortcutHookPathsTests
{
    [TestMethod]
    public void ProgramFilesAndUserDataUseSeparatePerUserDirectories()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        Assert.AreEqual(Path.Combine(localAppData, "ShortcutHook"), ShortcutHookPaths.UserDataRoot);
        Assert.AreEqual(Path.Combine(localAppData, "Programs", "ShortcutHook"), ShortcutHookPaths.ProgramRoot);
        Assert.AreNotEqual(ShortcutHookPaths.UserDataRoot, ShortcutHookPaths.ProgramRoot);
    }
}
