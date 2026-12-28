using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace PelagusWinds.Config;

public class ConfigurationManager<T> where T : class, IConfigVersion, new()
{
    private class MigrationInfo
    {
        public int FromVersion { get; set; }

        public int ToVersion { get; set; }

        public MethodInfo Method { get; set; } = null!;
    }

    private readonly ICoreAPI _api;
    private readonly string _configFileName;
    private readonly Dictionary<int, MethodInfo> _migrations;
    private readonly Dictionary<int, MethodInfo> _validators;
    private readonly string _logPrefix;

    public T? Current { get; set; }

    public ConfigurationManager(ICoreAPI api, string configFileName)
    {
        _api = api;
        _configFileName = configFileName;
        _logPrefix = "[" + typeof(T).Name + "]";
        _migrations = DiscoverMigrations();
        _validators = DiscoverValidators();
    }

    public T LoadConfiguration()
    {
        try
        {
            JObject? jObject = LoadRawConfig();
            if (jObject != null)
            {
                try
                {
                    int actualVersion = DetectActualVersion(jObject);
                    int claimedVersion = GetClaimedVersion(jObject);
                    _api.Logger.Debug($"{_logPrefix} Config claimed version: {claimedVersion}, detected version: {actualVersion}");
                    if (claimedVersion != actualVersion)
                    {
                        _api.Logger.Warning($"{_logPrefix} Version mismatch detected! Claimed: v{claimedVersion}, Actual structure: v{actualVersion}. Using detected version.");
                    }
                    int version = actualVersion > 0 ? actualVersion : claimedVersion;
                    if (version > 0)
                    {
                        return ProcessConfigWithVersion(jObject, version);
                    }
                }
                catch (Exception ex)
                {
                    _api.Logger.Warning(_logPrefix + " Failed to process config: " + ex.Message);
                    CreateUnparseableBackup();
                }
            }
        }
        catch (Exception ex2)
        {
            _api.Logger.Warning(_logPrefix + " Failed to load config: " + ex2.Message);
        }

        _api.Logger.Warning(_logPrefix + " Creating default configuration");
        Current = GetDefaultConfiguration();
        SaveConfiguration();
        return Current;
    }

    private void CreateUnparseableBackup()
    {
        try
        {
            string sourcePath = Path.Combine(GamePaths.ModConfig, _configFileName);
            if (File.Exists(sourcePath))
            {
                string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(_configFileName);
                string extension = Path.GetExtension(_configFileName);
                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string backupName = fileNameWithoutExtension + "_unparseable_" + timestamp + extension;
                string destPath = Path.Combine(GamePaths.ModConfig, backupName);
                File.Copy(sourcePath, destPath);
                _api.Logger.Notification(_logPrefix + " Created backup of unparseable config: " + backupName);
            }
        }
        catch (Exception ex)
        {
            _api.Logger.Warning(_logPrefix + " Failed to create unparseable config backup: " + ex.Message);
        }
    }

    public void SaveConfiguration()
    {
        if (Current != null)
        {
            _api.StoreModConfig(Current, _configFileName);
        }
    }

    private T GetDefaultConfiguration()
    {
        return new T();
    }

    private JObject? LoadRawConfig()
    {
        try
        {
            string path = Path.Combine(GamePaths.ModConfig, _configFileName);
            if (File.Exists(path))
            {
                return JObject.Parse(File.ReadAllText(path));
            }
        }
        catch (Exception ex)
        {
            _api.Logger.Debug(_logPrefix + " Failed to load raw config: " + ex.Message);
        }
        return null;
    }

    private int GetClaimedVersion(JObject config)
    {
        try
        {
            JToken? jToken = config["Version"];
            return jToken != null ? jToken.Value<int>() : 0;
        }
        catch
        {
            return 0;
        }
    }

    private int DetectActualVersion(JObject config)
    {
        foreach (KeyValuePair<int, MethodInfo> item in _validators.OrderByDescending(kvp => kvp.Key))
        {
            int key = item.Key;
            MethodInfo value = item.Value;
            try
            {
                if (value.Invoke(null, new object[] { config }) is true)
                {
                    _api.Logger.Debug($"{_logPrefix} Structure matches v{key}");
                    return key;
                }
            }
            catch (Exception ex)
            {
                _api.Logger.Debug($"{_logPrefix} Validation failed for v{key}: {ex.Message}");
            }
        }
        return DetectVersionByStructure(config);
    }

    private int DetectVersionByStructure(JObject config)
    {
        if (config["Wind"] != null && config["Clouds"] != null)
        {
            if (config["Weather"] != null || config["Wind"]?["IntensityMultiplier"] != null)
            {
                return 3;
            }
            return 2;
        }
        if (config["StableTimeMin"] != null && config["Wind"] == null)
        {
            return 1;
        }
        return 0;
    }

    private T ProcessConfigWithVersion(JObject rawConfig, int version)
    {
        int latestVersion = new T().Version;
        if (version == latestVersion)
        {
            try
            {
                T? val = rawConfig.ToObject<T>();
                if (IsValidConfig(val))
                {
                    Current = val!;
                    _api.Logger.Notification($"{_logPrefix} Configuration loaded successfully (v{version})");
                    return Current;
                }
            }
            catch (Exception ex)
            {
                _api.Logger.Warning($"{_logPrefix} Failed to deserialize v{version} config: {ex.Message}");
            }
        }
        return MigrateToLatestVersion(rawConfig, version, latestVersion);
    }

    private T MigrateToLatestVersion(JObject sourceConfig, int fromVersion, int targetVersion)
    {
        if (fromVersion == targetVersion)
        {
            return sourceConfig.ToObject<T>() ?? new T();
        }

        CreateBackup(sourceConfig, fromVersion);
        List<MigrationInfo>? path = FindMigrationPath(fromVersion, targetVersion);
        if (path == null || path.Count == 0)
        {
            throw new InvalidOperationException($"No migration path found from v{fromVersion} to v{targetVersion}");
        }

        JObject jObject = sourceConfig;
        int currentVersion = fromVersion;
        foreach (MigrationInfo step in path)
        {
            _api.Logger.Notification($"{_logPrefix} Migrating configuration: v{currentVersion} -> v{step.ToVersion}");
            try
            {
                jObject = (JObject)step.Method.Invoke(null, new object[] { jObject, currentVersion })!;
                currentVersion = step.ToVersion;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Migration from v{currentVersion} to v{step.ToVersion} failed: {ex.Message}", ex);
            }
        }

        Current = jObject.ToObject<T>() ?? new T();
        SaveConfiguration();
        _api.Logger.Notification($"{_logPrefix} Configuration migrated successfully to v{targetVersion}");
        return Current;
    }

    private List<MigrationInfo>? FindMigrationPath(int fromVersion, int targetVersion)
    {
        List<MigrationInfo> list = new List<MigrationInfo>();
        int currentVersion = fromVersion;
        while (currentVersion < targetVersion)
        {
            MigrationInfo? migrationInfo = (from kvp in _migrations
                where kvp.Key == currentVersion
                select new MigrationInfo
                {
                    FromVersion = currentVersion,
                    ToVersion = currentVersion + 1,
                    Method = kvp.Value
                }).FirstOrDefault();

            if (migrationInfo == null)
            {
                _api.Logger.Error($"{_logPrefix} No migration found from v{currentVersion} to v{currentVersion + 1}");
                return null;
            }

            list.Add(migrationInfo);
            currentVersion = migrationInfo.ToVersion;
        }
        return list;
    }

    private Dictionary<int, MethodInfo> DiscoverMigrations()
    {
        Dictionary<int, MethodInfo> dictionary = new Dictionary<int, MethodInfo>();
        foreach (MethodInfo item in from m in typeof(T).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                 where m.GetCustomAttribute<ConfigMigrationAttribute>() != null
                 select m)
        {
            ConfigMigrationAttribute customAttribute = item.GetCustomAttribute<ConfigMigrationAttribute>()!;
            if (!ValidateMigrationMethod(item))
            {
                _api.Logger.Warning(_logPrefix + " Migration method " + item.Name + " has invalid signature");
                continue;
            }
            dictionary[customAttribute.FromVersion] = item;
            _api.Logger.Debug($"{_logPrefix} Discovered migration: v{customAttribute.FromVersion} -> v{customAttribute.ToVersion}");
        }
        return dictionary;
    }

    private Dictionary<int, MethodInfo> DiscoverValidators()
    {
        Dictionary<int, MethodInfo> dictionary = new Dictionary<int, MethodInfo>();
        foreach (MethodInfo item in from m in typeof(T).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                 where m.GetCustomAttribute<ConfigValidatorAttribute>() != null
                 select m)
        {
            ConfigValidatorAttribute customAttribute = item.GetCustomAttribute<ConfigValidatorAttribute>()!;
            if (!ValidateValidatorMethod(item))
            {
                _api.Logger.Warning(_logPrefix + " Validator method " + item.Name + " has invalid signature");
                continue;
            }
            dictionary[customAttribute.Version] = item;
            _api.Logger.Debug($"{_logPrefix} Discovered validator for v{customAttribute.Version}");
        }
        return dictionary;
    }

    private bool ValidateMigrationMethod(MethodInfo method)
    {
        ParameterInfo[] parameters = method.GetParameters();
        return method.ReturnType == typeof(JObject)
            && parameters.Length == 2
            && parameters[0].ParameterType == typeof(JObject)
            && parameters[1].ParameterType == typeof(int);
    }

    private bool ValidateValidatorMethod(MethodInfo method)
    {
        ParameterInfo[] parameters = method.GetParameters();
        return method.ReturnType == typeof(bool)
            && parameters.Length == 1
            && parameters[0].ParameterType == typeof(JObject);
    }

    private void CreateBackup(JObject config, int version)
    {
        try
        {
            string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(_configFileName);
            string extension = Path.GetExtension(_configFileName);
            string backupName = $"{fileNameWithoutExtension}_backup_v{version}{extension}";
            string contents = config.ToString(Formatting.Indented);
            File.WriteAllText(Path.Combine(GamePaths.ModConfig, backupName), contents);
            _api.Logger.Notification(_logPrefix + " Created config backup: " + backupName);
        }
        catch (Exception ex)
        {
            _api.Logger.Warning(_logPrefix + " Failed to create config backup: " + ex.Message);
        }
    }

    private bool IsValidConfig(T? config)
    {
        return config != null && config.Version > 0;
    }
}
