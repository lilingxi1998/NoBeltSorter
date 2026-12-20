using System.Collections.Generic;

namespace NoBeltSorter
{
    // 复制和粘贴只要求分拣器两端目标都在选区或蓝图内，不按距离、朝向或槽位判定完整性。
    internal static class NoBeltBlueprintTargets
    {
        internal static bool IsBlueprintEnabled()
        {
            var config = NoBeltSorterPlugin.NoBeltBlueprintEnabledConfig;
            return config != null && config.Value;
        }

        internal static bool IsBlueprintInserter(BlueprintBuilding building)
        {
            if (building == null)
            {
                return false;
            }

            PrefabDesc desc = LDB.models.Select(building.modelIndex)?.prefabDesc
                ?? LDB.items.Select(building.itemId)?.prefabDesc;
            return desc != null && desc.isInserter;
        }

        internal static bool IsCompleteSourceInserter(BuildTool tool, int inserterObjId, HashSet<int> selectedObjIds)
        {
            if (tool == null)
            {
                return false;
            }

            PlanetFactory factory = tool.factory;
            if (factory == null || selectedObjIds == null)
            {
                return false;
            }

            // 复制时按工厂连接的对象 ID 查选区；粘贴时则按蓝图建筑引用查找目标。
            factory.ReadObjectConn(inserterObjId, 0, out _, out int outputObjId, out _);
            factory.ReadObjectConn(inserterObjId, 1, out _, out int inputObjId, out _);
            if (outputObjId == 0 || inputObjId == 0)
            {
                return false;
            }

            return selectedObjIds.Contains(outputObjId) && selectedObjIds.Contains(inputObjId);
        }

        internal static bool IsCompleteBlueprintInserter(
            BlueprintBuilding building,
            HashSet<BlueprintBuilding> allBuildings)
        {
            if (building == null)
            {
                return false;
            }

            BlueprintBuilding inputObj = building.inputObj;
            if (inputObj == null)
            {
                return false;
            }

            BlueprintBuilding outputObj = building.outputObj;
            if (outputObj == null)
            {
                return false;
            }

            return allBuildings.Contains(inputObj) && allBuildings.Contains(outputObj);
        }

        internal static void StripBlueprintMarks(BlueprintData blueprint)
        {
            BlueprintBuilding[] buildings = blueprint?.buildings;
            if (buildings == null)
            {
                return;
            }

            int buildingCount = buildings.Length;
            for (int i = 0; i < buildingCount; i++)
            {
                BlueprintBuilding building = buildings[i];
                if (building == null)
                {
                    continue;
                }

                string content = building.content;
                if (string.IsNullOrEmpty(content))
                {
                    continue;
                }

                building.content = NoBeltPrebuildMark.StripMark(content);
            }
        }
    }
}
