using System;

namespace PelagusWinds.Config;

[AttributeUsage(AttributeTargets.Property)]
public class ConfigDescriptionAttribute : Attribute
{
    public string Description { get; }

    public ConfigDescriptionAttribute(string description)
    {
        Description = description;
    }
}
