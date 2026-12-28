using System;

namespace PelagusWinds.Config;

[AttributeUsage(AttributeTargets.Method)]
public class ConfigMigrationAttribute : Attribute
{
    public int FromVersion { get; }

    public int ToVersion { get; }

    public ConfigMigrationAttribute(int fromVersion, int toVersion)
    {
        FromVersion = fromVersion;
        ToVersion = toVersion;
    }
}
