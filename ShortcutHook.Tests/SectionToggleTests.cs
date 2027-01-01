using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ShortcutHookCore.Models;
using ShortcutHookCore.Security;
using ShortcutHookDaemon;

namespace ShortcutHook.Tests;

[TestClass]
[DoNotParallelize]
public class SectionToggleTests
{
    private static string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ShortcutHookTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [TestMethod]
    public void ConfigRoot_DefaultsAllSectionsToEnabled()
    {
        var cfg = new ConfigRoot();

        Assert.IsTrue(cfg.mouseEnabled);
        Assert.IsTrue(cfg.keyboardEnabled);
        Assert.IsTrue(cfg.touchpadEnabled);
        Assert.IsTrue(cfg.appTriggersEnabled);
    }

    [TestMethod]
    public void ConfigRoot_LegacyJsonWithoutSectionFlags_DeserializesAsEnabled()
    {
        const string legacyJson = """
        {
          "activeProfile": "Default",
          "profiles": [
            {
              "name": "Default",
              "bindings": [
                { "trigger": "mouse:double-right", "outputs": ["Ctrl+C"] }
              ]
            }
          ]
        }
        """;

        var cfg = JsonSerializer.Deserialize<ConfigRoot>(legacyJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.IsNotNull(cfg);
        Assert.IsTrue(cfg.mouseEnabled);
        Assert.IsTrue(cfg.keyboardEnabled);
        Assert.IsTrue(cfg.touchpadEnabled);
        Assert.IsTrue(cfg.appTriggersEnabled);
    }

    [TestMethod]
    public void DpapiHelper_SignAndVerify_PreservesSectionToggles()
    {
        string dir = CreateTempDir();
        try
        {
            var cfg = new ConfigRoot
            {
                mouseEnabled = false,
                keyboardEnabled = true,
                touchpadEnabled = false,
                appTriggersEnabled = false,
                profiles = new List<ProfileEntry>
                {
                    new()
                    {
                        name = "Default",
                        bindings = new List<BindingEntry>
                        {
                            new() { trigger = "key:Ctrl+Alt+C", outputs = new List<string> { "Ctrl+C" } }
                        }
                    }
                }
            };

            DpapiHelper.SignConfig(cfg, dir);
            Assert.IsTrue(DpapiHelper.VerifyConfig(cfg, dir));

            // Tampering with a section flag invalidates the HMAC signature
            cfg.mouseEnabled = true;
            Assert.IsFalse(DpapiHelper.VerifyConfig(cfg, dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [TestMethod]
    public void ConfigLoader_SkipsDisabledSectionsAndUpdatesEngineFlags()
    {
        string dir = CreateTempDir();
        try
        {
            string configPath = Path.Combine(dir, "shortcuts.json");
            var cfg = new ConfigRoot
            {
                mouseEnabled = false,
                keyboardEnabled = true,
                touchpadEnabled = false,
                appTriggersEnabled = false,
                profiles = new List<ProfileEntry>
                {
                    new()
                    {
                        name = "Default",
                        bindings = new List<BindingEntry>
                        {
                            new() { trigger = "mouse:double-right", outputs = new List<string> { "Ctrl+C" } },
                            new() { trigger = "key:Ctrl+Alt+K", outputs = new List<string> { "Ctrl+V" } },
                            new() { trigger = "touchpad:3f-tap", outputs = new List<string> { "Ctrl+Z" } },
                            new() { trigger = "launch:notepad.exe", outputs = new List<string> { "Ctrl+N" } },
                            new() { trigger = "exit:notepad.exe", outputs = new List<string> { "Ctrl+W" } },
                            new() { trigger = "focus:notepad.exe", outputs = new List<string> { "Ctrl+F" } },
                            new() { trigger = "blur:notepad.exe", outputs = new List<string> { "Ctrl+B" } },
                        }
                    }
                }
            };

            File.WriteAllText(configPath, JsonSerializer.Serialize(cfg));

            var (bindings, profileName, _) = ConfigLoader.LoadFromConfig(configPath);

            Assert.AreEqual("Default", profileName);
            Assert.IsFalse(ShortcutHookDaemon.ShortcutHook.MouseEnabled);
            Assert.IsTrue(ShortcutHookDaemon.ShortcutHook.KeyboardEnabled);
            Assert.IsFalse(ShortcutHookDaemon.ShortcutHook.TouchpadEnabled);
            Assert.IsFalse(ShortcutHookDaemon.ShortcutHook.AppTriggersEnabled);

            Assert.AreEqual(1, bindings.Length);
            Assert.AreEqual("key", bindings[0].Kind);
        }
        finally
        {
            ShortcutHookDaemon.ShortcutHook.MouseEnabled = true;
            ShortcutHookDaemon.ShortcutHook.KeyboardEnabled = true;
            ShortcutHookDaemon.ShortcutHook.TouchpadEnabled = true;
            ShortcutHookDaemon.ShortcutHook.AppTriggersEnabled = true;
            Directory.Delete(dir, true);
        }
    }

    [TestMethod]
    public void ConfigLoader_EmptyProfileWithMouseDisabled_DoesNotEmitDefaultMouseBindings()
    {
        string dir = CreateTempDir();
        try
        {
            string configPath = Path.Combine(dir, "shortcuts.json");
            var cfg = new ConfigRoot
            {
                mouseEnabled = false,
                profiles = new List<ProfileEntry>
                {
                    new() { name = "Default", bindings = new List<BindingEntry>() }
                }
            };

            File.WriteAllText(configPath, JsonSerializer.Serialize(cfg));

            var (bindings, _, _) = ConfigLoader.LoadFromConfig(configPath);
            Assert.AreEqual(0, bindings.Length);
            Assert.IsFalse(ShortcutHookDaemon.ShortcutHook.MouseEnabled);
        }
        finally
        {
            ShortcutHookDaemon.ShortcutHook.MouseEnabled = true;
            Directory.Delete(dir, true);
        }
    }

    [TestMethod]
    public void HookEngine_OnTouchpadGesture_IgnoredWhenTouchpadDisabled()
    {
        try
        {
            ShortcutHookDaemon.ShortcutHook.IgnoredApps.Clear();
            ShortcutHookDaemon.ShortcutHook.TouchpadEnabled = false;
            ShortcutHookDaemon.ShortcutHook.IsPaused = false;

            var binding = new ShortcutHookDaemon.ShortcutHook.Binding
            {
                Kind = "touchpad",
                TouchpadGesture = "3f-tap",
                Steps = new[]
                {
                    new ShortcutHookDaemon.ShortcutHook.ChainStep { IsTogglePause = true }
                }
            };
            ShortcutHookDaemon.ShortcutHook.LoadBindings(new[] { binding });

            // If TouchpadEnabled check didn't short-circuit, IsTogglePause would flip IsPaused to true
            ShortcutHookDaemon.ShortcutHook.OnTouchpadGesture("3f-tap");
            Thread.Sleep(50);
            Assert.IsFalse(ShortcutHookDaemon.ShortcutHook.IsPaused);

            // Confirm the same binding fires when re-enabled
            ShortcutHookDaemon.ShortcutHook.TouchpadEnabled = true;
            ShortcutHookDaemon.ShortcutHook.OnTouchpadGesture("3f-tap");
            Assert.IsTrue(SpinWait.SpinUntil(() => ShortcutHookDaemon.ShortcutHook.IsPaused, TimeSpan.FromSeconds(2)));
        }
        finally
        {
            ShortcutHookDaemon.ShortcutHook.IsPaused = false;
            ShortcutHookDaemon.ShortcutHook.TouchpadEnabled = true;
            ShortcutHookDaemon.ShortcutHook.LoadBindings(Array.Empty<ShortcutHookDaemon.ShortcutHook.Binding>());
        }
    }
}
