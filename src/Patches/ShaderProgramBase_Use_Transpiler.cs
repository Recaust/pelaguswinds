using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using PelagusWinds.Systems;
using Vintagestory.Client.NoObf;

namespace PelagusWinds.Patches;

[HarmonyPatch(typeof(ShaderProgramBase), nameof(ShaderProgramBase.Use))]
public static class ShaderProgramBase_Use_Transpiler
{
    public static void SetWindDirectionUniform(ShaderProgramBase program)
    {
        if (program.HasUniform("windDirection"))
        {
            program.Uniform("windDirection", WindDirectionRandomizer.WindDirection);
        }
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> list = new List<CodeInstruction>(instructions);
        MethodInfo helperMethod = AccessTools.Method(typeof(ShaderProgramBase_Use_Transpiler), nameof(SetWindDirectionUniform));

        for (int i = 0; i < list.Count - 1; i++)
        {
            if (list[i].opcode != OpCodes.Ldstr || !Equals(list[i].operand, "perceptionEffectIntensity"))
            {
                continue;
            }

            for (int j = i + 1; j < Math.Min(i + 10, list.Count); j++)
            {
                if ((list[j].opcode == OpCodes.Call || list[j].opcode == OpCodes.Callvirt)
                    && list[j].operand is MethodInfo mi
                    && mi.Name == nameof(ShaderProgramBase.Uniform))
                {
                    list.InsertRange(j + 1, new[]
                    {
                        new CodeInstruction(OpCodes.Ldarg_0),
                        new CodeInstruction(OpCodes.Call, helperMethod)
                    });
                    return list;
                }
            }

            break;
        }

        return list;
    }
}
