using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ShortcutHookCore.Models;

public sealed class ConfigRoot
{
    public bool altHScroll { get; set; } = false;
    public bool mouseEnabled { get; set; } = true;
    public bool keyboardEnabled { get; set; } = true;
    public bool touchpadEnabled { get; set; } = true;
    public bool appTriggersEnabled { get; set; } = true;
    public string activeProfile { get; set; } = "Default";
    public List<ProfileEntry> profiles { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? ignoredApps { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BindingEntry>? bindings { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? signature { get; set; }
}
