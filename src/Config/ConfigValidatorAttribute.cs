using System;

namespace PelagusWinds.Config;

[AttributeUsage(AttributeTargets.Method)]
public class ConfigValidatorAttribute : Attribute
{
    public int Version { get; }

    public ConfigValidatorAttribute(int version)
    {
        Version = version;
    }
}
