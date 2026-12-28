using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace PelagusWinds.Patches;

[HarmonyPatch]
public static class WeatherSystemClientPatch
{
    [HarmonyTargetMethod]
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(typeof(WeatherSystemClient), nameof(WeatherSystemClient.OnRenderFrame));
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> RemoveWindRandomness(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> list = new List<CodeInstruction>(instructions);

        FieldInfo surfaceWindField = AccessTools.Field(typeof(GlobalConstants), nameof(GlobalConstants.CurrentSurfaceWindSpeedClient));
        FieldInfo vec3fZField = AccessTools.Field(typeof(Vec3f), nameof(Vec3f.Z));
        FieldInfo surfaceWindRandCounterField = AccessTools.Field(typeof(WeatherSystemClient), "surfaceWindRandCounter");
        MethodInfo vec3fSetMethod = AccessTools.Method(typeof(Vec3f), nameof(Vec3f.Set), new[] { typeof(float), typeof(float), typeof(float) });

        // 1. Remove the "+ (float)num * surfaceWindSpeedSmoothed.X" perturbation from CurrentSurfaceWindSpeedClient.Set(...)
        for (int i = 0; i < list.Count; i++)
        {
            if (!list[i].LoadsField(surfaceWindField))
            {
                continue;
            }

            int setCallIndex = -1;
            for (int j = i + 1; j < list.Count && j < i + 50; j++)
            {
                if (list[j].Calls(vec3fSetMethod))
                {
                    setCallIndex = j;
                    break;
                }
            }

            if (setCallIndex == -1)
            {
                continue;
            }

            int zFieldIndex = -1;
            for (int k = i + 1; k < setCallIndex; k++)
            {
                if (list[k].LoadsField(vec3fZField))
                {
                    zFieldIndex = k;
                    break;
                }
            }

            if (zFieldIndex != -1)
            {
                int removeCount = setCallIndex - zFieldIndex - 1;
                if (removeCount > 0)
                {
                    RemoveRangePreservingLabels(list, zFieldIndex + 1, removeCount);
                }
            }

            break;
        }

        // 2. Remove the now-unused surfaceWindRandCounter update and num calculation right before it
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (!list[i].StoresField(surfaceWindRandCounterField))
            {
                continue;
            }

            int startIndex = i;
            while (startIndex > 0 && !(list[startIndex].opcode == OpCodes.Ldarg_0 && list[startIndex + 1].opcode == OpCodes.Ldarg_0))
            {
                startIndex--;
            }

            int endIndex = -1;
            for (int j = i + 1; j < list.Count && j < i + 50; j++)
            {
                if (list[j].IsStloc())
                {
                    endIndex = j;
                    break;
                }
            }

            if (endIndex != -1 && startIndex < i)
            {
                RemoveRangePreservingLabels(list, startIndex, endIndex - startIndex + 1);
            }

            break;
        }

        return list;
    }

    private static void RemoveRangePreservingLabels(List<CodeInstruction> list, int index, int count)
    {
        List<Label> labels = new List<Label>();
        List<ExceptionBlock> blocks = new List<ExceptionBlock>();
        for (int k = 0; k < count; k++)
        {
            labels.AddRange(list[index + k].labels);
            blocks.AddRange(list[index + k].blocks);
        }

        list.RemoveRange(index, count);

        if (index < list.Count)
        {
            list[index].labels.AddRange(labels);
            list[index].blocks.AddRange(blocks);
        }
    }
}
