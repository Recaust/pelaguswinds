using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using PelagusWinds.Systems;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace PelagusWinds.Patches;

public static class CloudRenderer_CloudTick_Transpiler
{
    public static void ApplyCloudTickPatch(Harmony harmony)
    {
        MethodInfo transpilerMethod = AccessTools.Method(typeof(CloudRenderer_CloudTick_Transpiler), nameof(Transpiler));

        MethodInfo? classicCloudTick = AccessTools.Method(typeof(CloudRenderer), nameof(CloudRenderer.CloudTick));
        if (classicCloudTick != null)
        {
            harmony.Patch(classicCloudTick, transpiler: new HarmonyMethod(transpilerMethod));
        }

        Type? volumetricMapType = AccessTools.TypeByName("FluffyClouds.CloudRendererMap") ?? AccessTools.TypeByName("CloudRendererMap");
        if (volumetricMapType != null)
        {
            MethodInfo? mapCloudTick = AccessTools.Method(volumetricMapType, "CloudTick");
            if (mapCloudTick != null)
            {
                harmony.Patch(mapCloudTick, transpiler: new HarmonyMethod(transpilerMethod));
            }
        }
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator ilGenerator, MethodBase original)
    {
        List<CodeInstruction> list = new List<CodeInstruction>(instructions);

        LocalBuilder randomSpeedLocal = ilGenerator.DeclareLocal(typeof(float));
        LocalBuilder windSpeedXLocal = ilGenerator.DeclareLocal(typeof(float));
        LocalBuilder windSpeedZLocal = ilGenerator.DeclareLocal(typeof(float));
        LocalBuilder windSpeedMagLocal = ilGenerator.DeclareLocal(typeof(float));
        LocalBuilder cloudDirLocal = ilGenerator.DeclareLocal(typeof(Vec2f));

        Type declaringType = original.DeclaringType!;
        FieldInfo randField = AccessTools.Field(declaringType, "rand");
        FieldInfo targetCloudSpeedXField = AccessTools.Field(declaringType, "targetCloudSpeedX");
        FieldInfo targetCloudSpeedZField = AccessTools.Field(declaringType, "targetCloudSpeedZ");
        FieldInfo cloudSpeedXField = AccessTools.Field(declaringType, "cloudSpeedX");
        FieldInfo cloudSpeedZField = AccessTools.Field(declaringType, "cloudSpeedZ");

        MethodInfo getCloudDirectionMethod = AccessTools.PropertyGetter(typeof(CloudDirectionRandomizer), nameof(CloudDirectionRandomizer.CloudDirection));
        MethodInfo getWindSpeedMethod = AccessTools.Method(typeof(DefaultShaderUniforms_Update_Transpiler), nameof(DefaultShaderUniforms_Update_Transpiler.GetHorizontalSurfaceWindSpeed));
        MethodInfo nextDoubleMethod = AccessTools.Method(typeof(Random), nameof(Random.NextDouble));
        FieldInfo vec2fXField = AccessTools.Field(typeof(Vec2f), nameof(Vec2f.X));
        FieldInfo vec2fYField = AccessTools.Field(typeof(Vec2f), nameof(Vec2f.Y));

        // Cache CloudDirectionRandomizer.CloudDirection at the start of CloudTick
        List<CodeInstruction> prologue = new List<CodeInstruction>
        {
            new CodeInstruction(OpCodes.Call, getCloudDirectionMethod),
            new CodeInstruction(OpCodes.Stloc, cloudDirLocal)
        };
        if (list.Count > 0)
        {
            prologue[0].MoveLabelsFrom(list[0]);
            prologue[0].MoveBlocksFrom(list[0]);
        }
        list.InsertRange(0, prologue);

        // 1. Replace targetCloudSpeedX = (float)rand.NextDouble() * 5f;
        for (int i = 0; i < list.Count - 8; i++)
        {
            if (list[i].opcode == OpCodes.Ldarg_0
                && list[i + 1].opcode == OpCodes.Ldarg_0
                && list[i + 2].LoadsField(randField)
                && list[i + 3].Calls(nextDoubleMethod)
                && list[i + 7].StoresField(targetCloudSpeedXField))
            {
                List<CodeInstruction> replacement = new List<CodeInstruction>
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, randField),
                    new CodeInstruction(OpCodes.Callvirt, nextDoubleMethod),
                    new CodeInstruction(OpCodes.Conv_R4),
                    new CodeInstruction(OpCodes.Ldc_R4, 5f),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Stloc, randomSpeedLocal),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldloc, cloudDirLocal),
                    new CodeInstruction(OpCodes.Ldfld, vec2fXField),
                    new CodeInstruction(OpCodes.Ldloc, randomSpeedLocal),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Stfld, targetCloudSpeedXField)
                };
                ReplaceRangePreservingLabels(list, i, 8, replacement);
                break;
            }
        }

        // 2. Replace targetCloudSpeedZ = (float)rand.NextDouble() * 0.5f;
        for (int i = 0; i < list.Count - 8; i++)
        {
            if (list[i].opcode == OpCodes.Ldarg_0
                && list[i + 1].opcode == OpCodes.Ldarg_0
                && list[i + 2].LoadsField(randField)
                && list[i + 3].Calls(nextDoubleMethod)
                && list[i + 7].StoresField(targetCloudSpeedZField))
            {
                List<CodeInstruction> replacement = new List<CodeInstruction>
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldloc, cloudDirLocal),
                    new CodeInstruction(OpCodes.Ldfld, vec2fYField),
                    new CodeInstruction(OpCodes.Ldloc, randomSpeedLocal),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Stfld, targetCloudSpeedZField)
                };
                ReplaceRangePreservingLabels(list, i, 8, replacement);
                break;
            }
        }

        // 3. Replace "float num = 3f * (float)weatherSys.WeatherDataAtPlayer.GetWindSpeed(...); cloudSpeedX += (targetCloudSpeedX + num - cloudSpeedX) * deltaTime;"
        for (int i = 0; i < list.Count - 20; i++)
        {
            if (list[i].opcode != OpCodes.Ldc_R4 || !Equals(list[i].operand, 3f) || !list[i + 14].IsStloc())
            {
                continue;
            }

            int stfldXIndex = -1;
            for (int j = i + 15; j < list.Count && j < i + 60; j++)
            {
                if (list[j].StoresField(cloudSpeedXField))
                {
                    stfldXIndex = j;
                    break;
                }
            }

            if (stfldXIndex != -1)
            {
                List<CodeInstruction> replacement = new List<CodeInstruction>
                {
                    new CodeInstruction(OpCodes.Ldc_R4, 3f),
                    new CodeInstruction(OpCodes.Call, getWindSpeedMethod),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Stloc, windSpeedMagLocal),

                    new CodeInstruction(OpCodes.Ldloc, cloudDirLocal),
                    new CodeInstruction(OpCodes.Ldfld, vec2fXField),
                    new CodeInstruction(OpCodes.Ldloc, windSpeedMagLocal),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Stloc, windSpeedXLocal),

                    new CodeInstruction(OpCodes.Ldloc, cloudDirLocal),
                    new CodeInstruction(OpCodes.Ldfld, vec2fYField),
                    new CodeInstruction(OpCodes.Ldloc, windSpeedMagLocal),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Stloc, windSpeedZLocal),

                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, cloudSpeedXField),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, targetCloudSpeedXField),
                    new CodeInstruction(OpCodes.Ldloc, windSpeedXLocal),
                    new CodeInstruction(OpCodes.Add),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, cloudSpeedXField),
                    new CodeInstruction(OpCodes.Sub),
                    new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Add),
                    new CodeInstruction(OpCodes.Stfld, cloudSpeedXField)
                };
                ReplaceRangePreservingLabels(list, i, stfldXIndex - i + 1, replacement);
                break;
            }
        }

        // 4. Replace "cloudSpeedZ += (targetCloudSpeedZ - cloudSpeedZ) * deltaTime;"
        for (int i = 0; i < list.Count - 10; i++)
        {
            if (list[i].opcode != OpCodes.Ldarg_0
                || list[i + 1].opcode != OpCodes.Ldarg_0
                || !list[i + 2].LoadsField(cloudSpeedZField))
            {
                continue;
            }

            int stfldZIndex = -1;
            for (int j = i + 3; j < list.Count && j < i + 30; j++)
            {
                if (list[j].StoresField(cloudSpeedZField))
                {
                    stfldZIndex = j;
                    break;
                }
            }

            if (stfldZIndex != -1)
            {
                List<CodeInstruction> replacement = new List<CodeInstruction>
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, cloudSpeedZField),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, targetCloudSpeedZField),
                    new CodeInstruction(OpCodes.Ldloc, windSpeedZLocal),
                    new CodeInstruction(OpCodes.Add),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, cloudSpeedZField),
                    new CodeInstruction(OpCodes.Sub),
                    new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Mul),
                    new CodeInstruction(OpCodes.Add),
                    new CodeInstruction(OpCodes.Stfld, cloudSpeedZField)
                };
                ReplaceRangePreservingLabels(list, i, stfldZIndex - i + 1, replacement);
                break;
            }
        }

        return list;
    }

    private static void ReplaceRangePreservingLabels(List<CodeInstruction> list, int index, int count, List<CodeInstruction> replacement)
    {
        for (int k = 0; k < count; k++)
        {
            replacement[0].labels.AddRange(list[index + k].labels);
            replacement[0].blocks.AddRange(list[index + k].blocks);
        }

        list.RemoveRange(index, count);
        list.InsertRange(index, replacement);
    }
}
