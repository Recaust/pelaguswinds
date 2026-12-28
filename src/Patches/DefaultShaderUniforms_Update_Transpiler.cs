using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace PelagusWinds.Patches;

[HarmonyPatch(typeof(DefaultShaderUniforms), nameof(DefaultShaderUniforms.Update))]
public static class DefaultShaderUniforms_Update_Transpiler
{
    public static float GetHorizontalSurfaceWindSpeed()
    {
        Vec3f wind = GlobalConstants.CurrentSurfaceWindSpeedClient;
        return (float)Math.Sqrt((double)wind.X * wind.X + (double)wind.Z * wind.Z);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> list = new List<CodeInstruction>(instructions);

        FieldInfo surfaceWindField = AccessTools.Field(typeof(GlobalConstants), nameof(GlobalConstants.CurrentSurfaceWindSpeedClient));
        FieldInfo vec3fXField = AccessTools.Field(typeof(Vec3f), nameof(Vec3f.X));
        FieldInfo windSpeedField = AccessTools.Field(typeof(DefaultShaderUniforms), nameof(DefaultShaderUniforms.WindSpeed));
        MethodInfo getWindSpeedMethod = AccessTools.Method(typeof(DefaultShaderUniforms_Update_Transpiler), nameof(GetHorizontalSurfaceWindSpeed));

        // Compute horizontal wind magnitude at the beginning of Update so WindSpeed is ready for all subsequent calculations.
        List<CodeInstruction> prefixInstructions = new List<CodeInstruction>
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, getWindSpeedMethod),
            new CodeInstruction(OpCodes.Stfld, windSpeedField)
        };

        if (list.Count > 0)
        {
            prefixInstructions[0].MoveLabelsFrom(list[0]);
            prefixInstructions[0].MoveBlocksFrom(list[0]);
        }

        list.InsertRange(0, prefixInstructions);

        // Remove the original "this.WindSpeed = GlobalConstants.CurrentSurfaceWindSpeedClient.X;" assignment
        // while preserving any branch target labels (such as the merge target after the RetroMode if/else block).
        for (int i = list.Count - 4; i >= prefixInstructions.Count; i--)
        {
            if (list[i].opcode == OpCodes.Ldarg_0
                && list[i + 1].LoadsField(surfaceWindField)
                && list[i + 2].LoadsField(vec3fXField)
                && list[i + 3].StoresField(windSpeedField))
            {
                List<Label> preservedLabels = new List<Label>();
                List<ExceptionBlock> preservedBlocks = new List<ExceptionBlock>();
                for (int k = 0; k < 4; k++)
                {
                    preservedLabels.AddRange(list[i + k].labels);
                    preservedBlocks.AddRange(list[i + k].blocks);
                }

                list.RemoveRange(i, 4);

                if (i < list.Count)
                {
                    list[i].labels.AddRange(preservedLabels);
                    list[i].blocks.AddRange(preservedBlocks);
                }
                else if (preservedLabels.Count > 0 || preservedBlocks.Count > 0)
                {
                    CodeInstruction nop = new CodeInstruction(OpCodes.Nop);
                    nop.labels.AddRange(preservedLabels);
                    nop.blocks.AddRange(preservedBlocks);
                    list.Add(nop);
                }
            }
        }

        // Replace remaining reads of GlobalConstants.CurrentSurfaceWindSpeedClient.X with this.WindSpeed,
        // mutating in-place to preserve labels and exception blocks.
        for (int i = list.Count - 2; i >= prefixInstructions.Count; i--)
        {
            if (list[i].LoadsField(surfaceWindField) && list[i + 1].LoadsField(vec3fXField))
            {
                list[i].opcode = OpCodes.Ldarg_0;
                list[i].operand = null;
                list[i + 1].opcode = OpCodes.Ldfld;
                list[i + 1].operand = windSpeedField;
            }
        }

        return list;
    }
}
