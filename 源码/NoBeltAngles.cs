using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NoBeltSorter
{
    internal static partial class NoBeltPlacement
    {
        private const float RelaxedThreshold = 181f;

        // 匹配指令和回退原版时共用同一组值。每个替换点都需要无参、返回 float 的方法。
        private const float Angle11 = 11f;
        private const float Angle14 = 14f;
        private const float Angle40 = 40f;
        private const float BeltFacingAngle = 80f;
        private const float EndpointRotationAngle = 24.1f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Threshold11() => NoBeltState.ManualNoBeltActive ? RelaxedThreshold : Angle11;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Threshold14() => NoBeltState.ManualNoBeltActive ? RelaxedThreshold : Angle14;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Threshold40() => NoBeltState.ManualNoBeltActive ? RelaxedThreshold : Angle40;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Threshold80() => NoBeltState.ManualNoBeltActive ? RelaxedThreshold : BeltFacingAngle;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Threshold241() => NoBeltState.ManualNoBeltActive ? RelaxedThreshold : EndpointRotationAngle;

        private static MethodInfo GetThresholdMethod(string name)
        {
            return typeof(NoBeltPlacement).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        }

        // 把 DeterminePreviews 中紧邻比较指令的角度常量替换为动态阈值：
        // 无带模式激活时返回 181°（禁用阈值），未激活时返回原常量。
        [HarmonyAfter("starfi5h.plugin.BuildToolOpt")]
        [HarmonyTranspiler]
        [HarmonyPatch(typeof(BuildTool_Inserter), nameof(BuildTool_Inserter.DeterminePreviews))]
        private static IEnumerable<CodeInstruction> DeterminePreviews_Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> list = new List<CodeInstruction>(instructions);
            MethodInfo threshold11Method = GetThresholdMethod(nameof(Threshold11));
            MethodInfo threshold14Method = GetThresholdMethod(nameof(Threshold14));
            MethodInfo threshold40Method = GetThresholdMethod(nameof(Threshold40));
            MethodInfo threshold80Method = GetThresholdMethod(nameof(Threshold80));
            MethodInfo threshold241Method = GetThresholdMethod(nameof(Threshold241));
            int instructionCount = list.Count;
            for (int i = 0; i < instructionCount; i++)
            {
                CodeInstruction current = list[i];
                if (current.opcode != OpCodes.Ldc_R4 || !(current.operand is float value))
                {
                    continue;
                }

                if (i + 1 >= instructionCount || !IsComparisonOpcode(list[i + 1].opcode))
                {
                    continue;
                }

                MethodInfo replacementMethod = null;
                if (Mathf.Approximately(value, Angle11))
                {
                    replacementMethod = threshold11Method;
                }
                else if (Mathf.Approximately(value, Angle14))
                {
                    replacementMethod = threshold14Method;
                }
                else if (Mathf.Approximately(value, Angle40))
                {
                    replacementMethod = threshold40Method;
                }
                else if (Mathf.Approximately(value, BeltFacingAngle))
                {
                    replacementMethod = threshold80Method;
                }
                else if (Mathf.Approximately(value, EndpointRotationAngle))
                {
                    replacementMethod = threshold241Method;
                }

                if (replacementMethod == null)
                {
                    continue;
                }

                // 保持原指令的标签和异常块位置，仅把常量加载改为无参方法调用。
                current.opcode = OpCodes.Call;
                current.operand = replacementMethod;
            }

            return list;
        }

        private static bool IsComparisonOpcode(OpCode opcode)
        {
            return opcode == OpCodes.Clt
                || opcode == OpCodes.Clt_Un
                || opcode == OpCodes.Cgt
                || opcode == OpCodes.Cgt_Un
                || opcode == OpCodes.Blt
                || opcode == OpCodes.Blt_S
                || opcode == OpCodes.Blt_Un
                || opcode == OpCodes.Blt_Un_S
                || opcode == OpCodes.Ble
                || opcode == OpCodes.Ble_S
                || opcode == OpCodes.Ble_Un
                || opcode == OpCodes.Ble_Un_S
                || opcode == OpCodes.Bgt
                || opcode == OpCodes.Bgt_S
                || opcode == OpCodes.Bgt_Un
                || opcode == OpCodes.Bgt_Un_S
                || opcode == OpCodes.Bge
                || opcode == OpCodes.Bge_S
                || opcode == OpCodes.Bge_Un
                || opcode == OpCodes.Bge_Un_S;
        }
    }
}
