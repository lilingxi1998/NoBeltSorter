using System.Collections.Generic;
using HarmonyLib;

namespace NoBeltSorter
{
    // 当前蓝图粘贴操作的状态。
    // 完整性只看蓝图内容；Allowed 仅在开关打开且蓝图完整时为 true。
    internal static class NoBeltPasteState
    {
        private static readonly HashSet<BlueprintBuilding> _allBuildingsScratch =
            new HashSet<BlueprintBuilding>();
        private static readonly List<BlueprintBuilding> _insertersScratch =
            new List<BlueprintBuilding>();

        internal static bool Evaluated;
        internal static BuildTool_BlueprintPaste Tool;
        internal static BlueprintData Blueprint;
        private static BlueprintBuilding[] _buildings;
        internal static bool Allowed;

        internal static void Ensure(BuildTool_BlueprintPaste tool)
        {
            if (tool == null)
            {
                Reset();
                return;
            }

            // 原版在粘贴面板移除建筑时保留蓝图对象，但会重建建筑数组。
            BlueprintData blueprint = tool.blueprint;
            BlueprintBuilding[] buildings = blueprint?.buildings;
            if (MatchesSnapshot(tool, blueprint, buildings))
            {
                return;
            }

            Evaluated = true;
            Tool = tool;
            Blueprint = blueprint;
            _buildings = buildings;
            Allowed = false;

            if (blueprint == null)
            {
                return;
            }

            if (!NoBeltBlueprintTargets.IsBlueprintEnabled())
            {
                return;
            }

            if (buildings == null)
            {
                return;
            }

            bool incomplete = false;
            try
            {
                HashSet<BlueprintBuilding> allBuildings = _allBuildingsScratch;
                List<BlueprintBuilding> inserters = _insertersScratch;

                // 目标可能排在分拣器之后，先收齐建筑，再检查两端引用。
                int buildingCount = buildings.Length;
                for (int i = 0; i < buildingCount; i++)
                {
                    BlueprintBuilding building = buildings[i];
                    if (building != null)
                    {
                        allBuildings.Add(building);
                        if (NoBeltBlueprintTargets.IsBlueprintInserter(building))
                        {
                            inserters.Add(building);
                        }
                    }
                }

                int inserterCount = inserters.Count;
                for (int i = 0; i < inserterCount; i++)
                {
                    BlueprintBuilding building = inserters[i];
                    if (!NoBeltBlueprintTargets.IsCompleteBlueprintInserter(building, allBuildings))
                    {
                        incomplete = true;
                        break;
                    }
                }

                Allowed = !incomplete;
            }
            finally
            {
                // 复用集合容量，但不跨次保留蓝图建筑引用。
                _allBuildingsScratch.Clear();
                _insertersScratch.Clear();
            }

            if (incomplete)
            {
                UIRealtimeTip.Popup("蓝图包含不完整的分拣器，改为普通操作。", false);
            }
        }

        internal static bool Matches(BuildTool_BlueprintPaste tool)
        {
            if (tool == null)
            {
                return false;
            }

            BlueprintData blueprint = tool.blueprint;
            return MatchesSnapshot(tool, blueprint, blueprint?.buildings);
        }

        private static bool MatchesSnapshot(
            BuildTool_BlueprintPaste tool, BlueprintData blueprint, BlueprintBuilding[] buildings)
        {
            return Evaluated
                && ReferenceEquals(Tool, tool)
                && ReferenceEquals(Blueprint, blueprint)
                && ReferenceEquals(_buildings, buildings);
        }

        internal static void Reset()
        {
            Evaluated = false;
            Tool = null;
            Blueprint = null;
            _buildings = null;
            Allowed = false;
        }
    }

    [HarmonyPatch]
    internal static class NoBeltBlueprintPastePatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_BlueprintPaste), "DeterminePreviewsPrestage")]
        private static void DeterminePreviewsPrestage_Prefix(BuildTool_BlueprintPaste __instance)
        {
            NoBeltPasteState.Ensure(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_BlueprintPaste), "_OnClose")]
        private static void OnClose_Postfix()
        {
            NoBeltPasteState.Reset();
        }
    }
}
