using System;
using System.Numerics;
using PelagusWinds.Network;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace PelagusWinds.Systems;

public abstract class DirectionRandomizer<TMessage> where TMessage : IDirectionMessage, new()
{
    protected ICoreServerAPI? serverApi;
    protected ICoreClientAPI? clientApi;
    protected IServerNetworkChannel? serverChannel;
    protected IClientNetworkChannel? clientChannel;

    protected Random random = new Random();
    protected DateTime sinceLastChange = DateTime.Now;
    protected TimeSpan changeDuration;
    protected TimeSpan stableDuration;
    protected bool isChanging;

    protected Vec2f currentDirection = new Vec2f(1f, 0f);
    protected Vec2f oldDirection = new Vec2f(1f, 0f);
    protected Vec2f targetDirection = new Vec2f(1f, 0f);

    protected long clientEventListener;
    protected long serverEventListener;

    public Vec2f CurrentDirection => currentDirection;

    protected abstract (int stableMin, int stableMax, int changeMin, int changeMax) GetTimingConfig();

    protected abstract bool ShouldUpdate();

    protected abstract TMessage CreateMessage();

    protected abstract void RegisterMessageHandlers(IServerNetworkChannel? serverChannel, IClientNetworkChannel? clientChannel);

    public abstract void SendToPlayer(IServerPlayer player);

    protected virtual Vec2f GetInitialDirection()
    {
        return GenerateRandomDirection();
    }

    public virtual void Start(ICoreAPI api)
    {
        random = new Random();
        Vec2f initialDirection = GetInitialDirection();
        currentDirection.X = initialDirection.X;
        currentDirection.Y = initialDirection.Y;
    }

    public virtual void StartServerSide(ICoreServerAPI api, IServerNetworkChannel channel)
    {
        serverApi = api;
        serverChannel = channel;
        RegisterMessageHandlers(channel, null);
        serverEventListener = api.Event.RegisterGameTickListener(OnGameTick, 100);
        UpdateDirection();
    }

    public virtual void StartClientSide(ICoreClientAPI api, IClientNetworkChannel channel)
    {
        clientApi = api;
        clientChannel = channel;
        RegisterMessageHandlers(null, channel);
    }

    public virtual void Dispose()
    {
        if (clientApi != null && clientEventListener != 0L)
        {
            clientApi.Event.UnregisterGameTickListener(clientEventListener);
            clientEventListener = 0L;
        }

        if (serverApi != null && serverEventListener != 0L)
        {
            serverApi.Event.UnregisterGameTickListener(serverEventListener);
            serverEventListener = 0L;
        }
    }

    protected virtual void OnGameTick(float dt)
    {
        DateTime now = DateTime.Now;
        TimeSpan elapsed = now - sinceLastChange;

        if (isChanging)
        {
            if (elapsed >= changeDuration)
            {
                currentDirection.X = targetDirection.X;
                currentDirection.Y = targetDirection.Y;
                isChanging = false;
                sinceLastChange = now;
                if (clientApi != null && clientEventListener != 0L)
                {
                    clientApi.Event.UnregisterGameTickListener(clientEventListener);
                    clientEventListener = 0L;
                }
            }
            else
            {
                InterpolateDirection(elapsed);
            }
        }
        else if (serverApi != null && elapsed >= stableDuration && ShouldUpdate())
        {
            isChanging = true;
            UpdateDirection();
            BroadcastUpdate();
            sinceLastChange = now;
        }
    }

    protected virtual void InterpolateDirection(TimeSpan elapsed)
    {
        if (changeDuration.TotalMilliseconds <= 0.0)
        {
            currentDirection.X = targetDirection.X;
            currentDirection.Y = targetDirection.Y;
            return;
        }

        float amount = Math.Clamp((float)(elapsed.TotalMilliseconds / changeDuration.TotalMilliseconds), 0f, 1f);
        Quaternion q1 = new Quaternion(oldDirection.X, 0f, oldDirection.Y, 1f);
        Quaternion q2 = new Quaternion(targetDirection.X, 0f, targetDirection.Y, 1f);
        Quaternion q = Quaternion.Slerp(q1, q2, amount);
        Vec3d vec = new Vec3d(q.X, 0.0, q.Z);
        if (vec.LengthSq() > 1e-12)
        {
            vec.Normalize();
            currentDirection.X = (float)vec.X;
            currentDirection.Y = (float)vec.Z;
        }
    }

    protected virtual void UpdateDirection()
    {
        Vec2f next = GenerateRandomDirection();
        targetDirection.X = next.X;
        targetDirection.Y = next.Y;
        oldDirection.X = currentDirection.X;
        oldDirection.Y = currentDirection.Y;

        var (stableMin, stableMax, changeMin, changeMax) = GetTimingConfig();
        changeDuration = TimeSpan.FromSeconds(random.Next(Math.Min(changeMin, changeMax), Math.Max(changeMin, changeMax) + 1));
        stableDuration = TimeSpan.FromSeconds(random.Next(Math.Min(stableMin, stableMax), Math.Max(stableMin, stableMax) + 1));
    }

    protected virtual Vec2f GenerateRandomDirection()
    {
        double angle = random.NextDouble() * Math.PI * 2.0;
        return new Vec2f((float)Math.Cos(angle), (float)Math.Sin(angle));
    }

    protected virtual void BroadcastUpdate()
    {
        serverChannel?.BroadcastPacket(CreateMessage());
    }

    protected virtual void OnMessageReceived(TMessage message)
    {
        if (isChanging != message.isChanging)
        {
            sinceLastChange = DateTime.Now;
        }

        isChanging = message.isChanging;
        changeDuration = message.changeDuration;
        currentDirection = message.currentDirection ?? new Vec2f(1f, 0f);
        oldDirection = message.oldDirection ?? new Vec2f(1f, 0f);
        targetDirection = message.targetDirection ?? new Vec2f(1f, 0f);

        if (clientEventListener == 0L && clientApi != null)
        {
            clientEventListener = clientApi.Event.RegisterGameTickListener(OnGameTick, 100);
        }
    }

    protected TMessage PopulateBaseMessage(TMessage message)
    {
        message.isChanging = isChanging;
        message.changeDuration = changeDuration;
        message.currentDirection = currentDirection;
        message.oldDirection = oldDirection;
        message.targetDirection = targetDirection;
        return message;
    }
}
