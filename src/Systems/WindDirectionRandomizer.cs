using PelagusWinds.Config;
using PelagusWinds.Network;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace PelagusWinds.Systems;

public class WindDirectionRandomizer : DirectionRandomizer<WindDirectionMessage>
{
    private PelagusWindsConfig config = new PelagusWindsConfig();
    private ICoreAPI? coreApi;

    private static WindDirectionRandomizer? Instance;

    public static Vec2f WindDirection => Instance?.CurrentDirection ?? new Vec2f(1f, 0f);

    public override void Start(ICoreAPI api)
    {
        Instance = this;
        coreApi = api;
        base.Start(api);
        api.Event.OnGetWindSpeed += OnGetWindSpeed;
    }

    public void Initialize(PelagusWindsConfig config)
    {
        this.config = config;
    }

    public override void Dispose()
    {
        if (coreApi != null)
        {
            coreApi.Event.OnGetWindSpeed -= OnGetWindSpeed;
            coreApi = null;
        }

        if (Instance == this)
        {
            Instance = null;
        }

        base.Dispose();
    }

    protected override (int stableMin, int stableMax, int changeMin, int changeMax) GetTimingConfig()
    {
        return (config.Wind.StableTimeMin, config.Wind.StableTimeMax, config.Wind.ChangeTimeMin, config.Wind.ChangeTimeMax);
    }

    protected override bool ShouldUpdate()
    {
        return true;
    }

    protected override WindDirectionMessage CreateMessage()
    {
        return PopulateBaseMessage(new WindDirectionMessage());
    }

    protected override void RegisterMessageHandlers(IServerNetworkChannel? serverChannel, IClientNetworkChannel? clientChannel)
    {
        serverChannel?.RegisterMessageType(typeof(WindDirectionMessage));
        clientChannel?.RegisterMessageType(typeof(WindDirectionMessage)).SetMessageHandler<WindDirectionMessage>(OnMessageReceived);
    }

    public override void SendToPlayer(IServerPlayer player)
    {
        serverChannel?.SendPacket(CreateMessage(), player);
    }

    private void OnGetWindSpeed(Vec3d pos, ref Vec3d windSpeed)
    {
        double speed = windSpeed.X;
        windSpeed.Z = currentDirection.Y * speed;
        windSpeed.X = currentDirection.X * speed;
    }
}
