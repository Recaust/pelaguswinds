using System;
using ProtoBuf;
using Vintagestory.API.MathTools;

namespace PelagusWinds.Network;

[ProtoContract]
public class CloudDirectionMessage : IDirectionMessage
{
    [ProtoMember(1)]
    public bool isChanging { get; set; }

    [ProtoMember(2)]
    public TimeSpan changeDuration { get; set; }

    [ProtoMember(3)]
    public Vec2f currentDirection { get; set; } = new Vec2f(1f, 0f);

    [ProtoMember(4)]
    public Vec2f oldDirection { get; set; } = new Vec2f(1f, 0f);

    [ProtoMember(5)]
    public Vec2f targetDirection { get; set; } = new Vec2f(1f, 0f);

    [ProtoMember(6)]
    public int syncType { get; set; }
}
