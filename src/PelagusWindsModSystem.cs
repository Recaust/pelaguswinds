using HarmonyLib;
using PelagusWinds.Config;
using PelagusWinds.Systems;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace PelagusWinds;

public class PelagusWindsModSystem : ModSystem
{
    private readonly WindDirectionRandomizer windDirectionRandomizer = new WindDirectionRandomizer();
    private readonly CloudDirectionRandomizer cloudDirectionRandomizer = new CloudDirectionRandomizer();

    private Harmony? _harmony;
    private ICoreServerAPI? _serverApi;

    private const string ConfigFilename = "pelagus_winds.json";

    public override void Start(ICoreAPI api)
    {
        PelagusWindsConfig config = new ConfigurationManager<PelagusWindsConfig>(api, ConfigFilename).LoadConfiguration();
        windDirectionRandomizer.Initialize(config);
        cloudDirectionRandomizer.Initialize(config);
        windDirectionRandomizer.Start(api);
        cloudDirectionRandomizer.Start(api);

        string version = Mod?.Info?.Version ?? "unknown";
        api.Logger.Notification($"PelagusWinds v{version} loaded on {GameVersion.LongGameVersion}");
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        _serverApi = api;
        IServerNetworkChannel channel = api.Network.RegisterChannel("pelaguswinds");
        windDirectionRandomizer.StartServerSide(api, channel);
        cloudDirectionRandomizer.StartServerSide(api, channel);
        api.Event.PlayerJoin += OnPlayerJoined;
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        IClientNetworkChannel channel = api.Network.RegisterChannel("pelaguswinds");
        windDirectionRandomizer.StartClientSide(api, channel);
        cloudDirectionRandomizer.StartClientSide(api, channel);

        string harmonyId = Mod?.Info?.ModID ?? "pelaguswinds";
        if (!Harmony.HasAnyPatches(harmonyId))
        {
            _harmony = new Harmony(harmonyId);
            cloudDirectionRandomizer.SetHarmonyInstance(_harmony);
            _harmony.PatchAll(typeof(PelagusWindsModSystem).Assembly);
        }
    }

    private void OnPlayerJoined(IServerPlayer byPlayer)
    {
        windDirectionRandomizer.SendToPlayer(byPlayer);
        cloudDirectionRandomizer.SendToPlayer(byPlayer);
    }

    public override void Dispose()
    {
        if (_serverApi != null)
        {
            _serverApi.Event.PlayerJoin -= OnPlayerJoined;
            _serverApi = null;
        }

        windDirectionRandomizer.Dispose();
        cloudDirectionRandomizer.Dispose();

        if (_harmony != null && Harmony.HasAnyPatches(_harmony.Id))
        {
            _harmony.UnpatchAll(_harmony.Id);
            _harmony = null;
        }

        base.Dispose();
    }
}
