using HarmonyLib;
using PelagusWinds.Config;
using PelagusWinds.Network;
using PelagusWinds.Patches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace PelagusWinds.Systems;

public class CloudDirectionRandomizer : DirectionRandomizer<CloudDirectionMessage>
{
    private PelagusWindsConfig config = new PelagusWindsConfig();

    private static CloudDirectionRandomizer? Instance;

    private bool _cloudPatchApplied;
    private Harmony? _harmonyInstance;

    public static Vec2f CloudDirection => Instance?.GetEffectiveDirection() ?? new Vec2f(1f, 0f);

    public void SetHarmonyInstance(Harmony harmony)
    {
        _harmonyInstance = harmony;
    }

    public override void Start(ICoreAPI api)
    {
        Instance = this;
        base.Start(api);
    }

    public void Initialize(PelagusWindsConfig config)
    {
        this.config = config;
    }

    public override void Dispose()
    {
        _cloudPatchApplied = false;
        _harmonyInstance = null;

        if (Instance == this)
        {
            Instance = null;
        }

        base.Dispose();
    }

    protected override (int stableMin, int stableMax, int changeMin, int changeMax) GetTimingConfig()
    {
        return (config.Clouds.StableTimeMin, config.Clouds.StableTimeMax, config.Clouds.ChangeTimeMin, config.Clouds.ChangeTimeMax);
    }

    protected override Vec2f GetInitialDirection()
    {
        if (config.Clouds.SyncType != 1)
        {
            return base.GetInitialDirection();
        }
        return WindDirectionRandomizer.WindDirection;
    }

    protected override bool ShouldUpdate()
    {
        return config.Clouds.SyncType == 2;
    }

    protected override CloudDirectionMessage CreateMessage()
    {
        CloudDirectionMessage message = PopulateBaseMessage(new CloudDirectionMessage());
        message.syncType = config.Clouds.SyncType;
        return message;
    }

    protected override void RegisterMessageHandlers(IServerNetworkChannel? serverChannel, IClientNetworkChannel? clientChannel)
    {
        serverChannel?.RegisterMessageType(typeof(CloudDirectionMessage));
        clientChannel?.RegisterMessageType(typeof(CloudDirectionMessage)).SetMessageHandler<CloudDirectionMessage>(OnCloudMessageReceived);
    }

    public override void SendToPlayer(IServerPlayer player)
    {
        serverChannel?.SendPacket(CreateMessage(), player);
    }

    public Vec2f GetEffectiveDirection()
    {
        return config.Clouds.SyncType switch
        {
            0 => new Vec2f(1f, 0f),
            1 => WindDirectionRandomizer.WindDirection,
            2 => CurrentDirection,
            _ => new Vec2f(0.5f, 0.5f),
        };
    }

    private void OnCloudMessageReceived(CloudDirectionMessage message)
    {
        config.Clouds.SyncType = message.syncType;

        if (!_cloudPatchApplied && (message.syncType == 1 || message.syncType == 2) && _harmonyInstance != null)
        {
            CloudRenderer_CloudTick_Transpiler.ApplyCloudTickPatch(_harmonyInstance);
            _cloudPatchApplied = true;
            clientApi?.Logger.Notification($"PelagusWinds: Cloud tick patch applied for syncType {message.syncType}");
        }

        OnMessageReceived(message);
    }
}
