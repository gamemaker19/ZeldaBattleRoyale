namespace Editor;

public class Script
{
    public string command { get; set; }
    public string description { get; set; }
    public string category { get; set; }
    public Action<string[]> action { get; set; }

    public Script(string command, string description, string category, Action<string[]> action)
    {
        this.command = command;
        this.description = description;
        this.category = category;
        this.action = action;
    }
}

[AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class ScriptAttribute : Attribute
{
    public string command { get; } = "";
    public string description { get; } = "";
    public string category { get; } = "";

    public ScriptAttribute()
    {
    }

    public ScriptAttribute(string command, string description = "", string category = "")
    {
        this.command = command;
        this.description = description;
        this.category = category;
    }
}
