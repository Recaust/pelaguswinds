using System;
using Vintagestory.API.MathTools;

namespace PelagusWinds.Network;

public interface IDirectionMessage
{
    bool isChanging { get; set; }

    TimeSpan changeDuration { get; set; }

    Vec2f currentDirection { get; set; }

    Vec2f oldDirection { get; set; }

    Vec2f targetDirection { get; set; }
}
