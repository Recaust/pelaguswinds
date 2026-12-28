using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PelagusWinds.Config;

[JsonConverter(typeof(ConfigWithDescriptionsConverter))]
public class PelagusWindsConfig : IConfigVersion
{
    public class WindConfig
    {
        [ConfigDescription("Minimum time (seconds) the wind stays constant")]
        public int StableTimeMin { get; set; } = 40;

        [ConfigDescription("Maximum time (seconds) the wind stays constant")]
        public int StableTimeMax { get; set; } = 120;

        [ConfigDescription("Minimum time (seconds) for gradual wind direction changes")]
        public int ChangeTimeMin { get; set; } = 25;

        [ConfigDescription("Maximum time (seconds) for gradual wind direction changes")]
        public int ChangeTimeMax { get; set; } = 50;
    }

    public class CloudConfig
    {
        [ConfigDescription("Cloud sync mode: 0=disabled, 1=follow wind, 2=independent")]
        public int SyncType { get; set; } = 2;

        [ConfigDescription("Minimum time (seconds) clouds stay in direction (when SyncType=2)")]
        public int StableTimeMin { get; set; } = 300;

        [ConfigDescription("Maximum time (seconds) clouds stay in same direction (when SyncType=2)")]
        public int StableTimeMax { get; set; } = 1500;

        [ConfigDescription("Minimum time (seconds) for cloud direction changes (when SyncType=2)")]
        public int ChangeTimeMin { get; set; } = 30;

        [ConfigDescription("Maximum time (seconds) for cloud direction changes (when SyncType=2)")]
        public int ChangeTimeMax { get; set; } = 70;
    }

    [ConfigDescription("Config file version - please do not edit this value")]
    public int Version { get; set; } = 2;

    [ConfigDescription("=== WIND DIRECTION RANDOMIZER SETTINGS ===")]
    public WindConfig Wind { get; set; }

    [ConfigDescription("=== CLOUD DIRECTION RANDOMIZER SETTINGS ===")]
    public CloudConfig Clouds { get; set; }

    public PelagusWindsConfig()
    {
        Wind = new WindConfig();
        Clouds = new CloudConfig();
    }

    [ConfigValidator(1)]
    private static bool ValidateV1Structure(JObject config)
    {
        if (config["StableTimeMin"] != null && config["Wind"] == null)
        {
            JToken? versionToken = config["Version"];
            return versionToken == null || versionToken.Value<int>() == 1;
        }
        return false;
    }

    [ConfigValidator(2)]
    private static bool ValidateV2Structure(JObject config)
    {
        if (config["Wind"] != null && config["Clouds"] != null)
        {
            JToken? versionToken = config["Version"];
            return versionToken != null && versionToken.Value<int>() == 2;
        }
        return false;
    }

    [ConfigMigration(1, 2)]
    private static JObject MigrateV1ToV2(JObject oldConfig, int fromVersion)
    {
        return new JObject
        {
            ["Version"] = 2,
            ["Wind"] = new JObject
            {
                ["StableTimeMin"] = oldConfig["StableTimeMin"] ?? (JToken)40,
                ["StableTimeMax"] = oldConfig["StableTimeMax"] ?? (JToken)120,
                ["ChangeTimeMin"] = oldConfig["ChangeTimeMin"] ?? (JToken)25,
                ["ChangeTimeMax"] = oldConfig["ChangeTimeMax"] ?? (JToken)50
            },
            ["Clouds"] = new JObject
            {
                ["SyncType"] = 2,
                ["StableTimeMin"] = 300,
                ["StableTimeMax"] = 1500,
                ["ChangeTimeMin"] = 30,
                ["ChangeTimeMax"] = 70
            }
        };
    }
}
