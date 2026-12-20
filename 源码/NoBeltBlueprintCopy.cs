using System.Collections.Generic;
using HarmonyLib;

namespace NoBeltSorter
{
    // 仅在开关开启且选区内没有不完整分拣器时，才允许跳过原版绑定检查。
    internal static class NoBeltCopyState
    {
        private static HashSet<int> _evaluatedSelection;

        internal static bool Evaluated;
        internal static BuildTool_BlueprintCopy Tool;
        internal static bool IncompletePrompted;
        internal static bool Allowed;

        internal static void Evaluate(BuildTool_BlueprintCopy tool, bool allowPopup, bool force = false)
        {
            if (tool == null)
            {
                Reset();
                return;
            }

            HashSet<int> selected = tool.selectedObjIds;
            bool enabled = NoBeltBlueprintTargets.IsBlueprintEnabled();
            if (!force
                && Evaluated
                && ReferenceEquals(Tool, tool)
                && (!enabled || SelectionEquals(selected)))
            {
                return;
            }

            Evaluated = true;
            Tool = tool;
            Allowed = false;

            // 配置变化会重置缓存，关闭时无需复制和扫描选区。
            if (!enabled)
            {
                _evaluatedSelection = null;
                return;
            }

            bool incomplete = CacheSelectionAndCheckIncomplete(tool, selected);
            Allowed = !incomplete;

            // 静默检查也会消耗本次提示机会，直到选区恢复完整或状态重置。
            if (incomplete && !IncompletePrompted)
            {
                IncompletePrompted = true;
                if (allowPopup)
                {
                    UIRealtimeTip.Popup("选区包含不完整的分拣器，改为普通操作。", false);
                }
            }
            else if (!incomplete)
            {
                IncompletePrompted = false;
            }
        }

        private static bool CacheSelectionAndCheckIncomplete(BuildTool_BlueprintCopy tool, HashSet<int> selected)
        {
            bool incomplete = false;
            if (selected == null)
            {
                _evaluatedSelection = null;
                return incomplete;
            }

            HashSet<int> snapshot = _evaluatedSelection;
            if (snapshot == null)
            {
                snapshot = new HashSet<int>(selected.Count);
                _evaluatedSelection = snapshot;
            }
            else
            {
                snapshot.Clear();
            }

            foreach (int objId in selected)
            {
                // 找到首个缺失目标后仍要补齐快照，供下次比较整个选区。
                snapshot.Add(objId);
                if (incomplete)
                {
                    continue;
                }

                PrefabDesc desc = tool.GetPrefabDesc(objId);
                if (desc == null || !desc.isInserter)
                {
                    continue;
                }

                if (!NoBeltBlueprintTargets.IsCompleteSourceInserter(tool, objId, selected))
                {
                    incomplete = true;
                }
            }

            return incomplete;
        }

        private static bool SelectionEquals(HashSet<int> selected)
        {
            if (selected == null)
            {
                return _evaluatedSelection == null;
            }

            return _evaluatedSelection != null && _evaluatedSelection.SetEquals(selected);
        }

        internal static void Reset()
        {
            Evaluated = false;
            Tool = null;
            _evaluatedSelection = null;
            IncompletePrompted = false;
            Allowed = false;
        }
    }

    [HarmonyPatch]
    internal static class NoBeltBlueprintCopyPatches
    {
        // 复制工具选中内容变化后会调用 DeterminePreviews；在这里按当前选区重新判定。
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_BlueprintCopy), nameof(BuildTool_BlueprintCopy.DeterminePreviews))]
        private static void DeterminePreviews_Prefix(BuildTool_BlueprintCopy __instance)
        {
            NoBeltCopyState.Evaluate(__instance, allowPopup: true);
        }

        // 生成蓝图前重新确认，确保 CheckInserterDataLegal 使用最新选区状态。
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_BlueprintCopy), nameof(BuildTool_BlueprintCopy.GenerateBlueprintData))]
        private static void GenerateBlueprintData_Prefix(BuildTool_BlueprintCopy __instance)
        {
            NoBeltCopyState.Evaluate(__instance, allowPopup: true, force: true);
        }

        // 复制允许时，对选中的完整分拣器跳过原版端点-槽位绑定检查。
        // 原版 ArrangeSelection 已经正常移除了两端目标都未选中的无效分拣器。
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_BlueprintCopy), nameof(BuildTool_BlueprintCopy.CheckInserterDataLegal))]
        private static bool CheckInserterDataLegal_Prefix(
            BuildTool_BlueprintCopy __instance,
            int _objId,
            ref bool __result)
        {
            if (!NoBeltCopyState.Evaluated || !ReferenceEquals(NoBeltCopyState.Tool, __instance))
            {
                NoBeltCopyState.Evaluate(__instance, allowPopup: false);
            }

            if (!NoBeltCopyState.Allowed)
            {
                return true;
            }

            HashSet<int> selected = __instance.selectedObjIds;
            if (selected == null || !selected.Contains(_objId))
            {
                return true;
            }

            PrefabDesc desc = __instance.GetPrefabDesc(_objId);
            if (desc == null || !desc.isInserter)
            {
                return true;
            }

            __result = true;
            return false;
        }

        // 即使开关关闭，也不把待建造标记带入新蓝图。
        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_BlueprintCopy), nameof(BuildTool_BlueprintCopy.GenerateBlueprintData))]
        private static void GenerateBlueprintData_Postfix(BuildTool_BlueprintCopy __instance)
        {
            NoBeltBlueprintTargets.StripBlueprintMarks(__instance.blueprint);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_BlueprintCopy), "_OnOpen")]
        private static void OnOpen_Postfix()
        {
            NoBeltCopyState.Reset();
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_BlueprintCopy), "_OnClose")]
        private static void OnClose_Postfix()
        {
            NoBeltCopyState.Reset();
        }
    }
}
