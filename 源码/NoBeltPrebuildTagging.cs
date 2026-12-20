using System;
using HarmonyLib;

namespace NoBeltSorter
{
    // CreatePrebuilds 返回前会清空预览，因此先记录放置方式，再在每次入池后逐个打标。
    internal static class NoBeltCreationState
    {
        internal static bool ManualNoBelt;
        internal static bool PasteOperationActive;
        internal static bool PasteAllowed;

        internal static void Clear()
        {
            ManualNoBelt = false;
            PasteOperationActive = false;
            PasteAllowed = false;
        }
    }

    [HarmonyPatch]
    internal static class NoBeltPrebuildTaggingPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_Inserter), nameof(BuildTool_Inserter.CreatePrebuilds))]
        private static void InserterCreatePrebuilds_Prefix()
        {
            NoBeltCreationState.ManualNoBelt = NoBeltState.ManualNoBeltActive;
            NoBeltCreationState.PasteOperationActive = false;
            NoBeltCreationState.PasteAllowed = false;
        }

        // 两条创建路径均在正常返回和异常退出时清理；void finalizer 不替换原版异常。
        [HarmonyFinalizer]
        [HarmonyPatch(typeof(BuildTool_Inserter), nameof(BuildTool_Inserter.CreatePrebuilds))]
        private static void InserterCreatePrebuilds_Finalizer()
        {
            NoBeltCreationState.Clear();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_BlueprintPaste), nameof(BuildTool_BlueprintPaste.CreatePrebuilds))]
        private static void BlueprintPasteCreatePrebuilds_Prefix(BuildTool_BlueprintPaste __instance)
        {
            NoBeltCreationState.Clear();
            NoBeltPasteState.Ensure(__instance);
            NoBeltCreationState.PasteOperationActive = true;
            NoBeltCreationState.PasteAllowed = NoBeltPasteState.Matches(__instance)
                && NoBeltPasteState.Allowed;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(BuildTool_BlueprintPaste), nameof(BuildTool_BlueprintPaste.CreatePrebuilds))]
        private static void BlueprintPasteCreatePrebuilds_Finalizer()
        {
            NoBeltCreationState.Clear();
        }

        // 沿用创建开始时的判定，不为每个对象重读配置；不允许打标时原样保留 content。
        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.AddPrebuildDataWithComponents))]
        private static void AddPrebuildDataWithComponents_Postfix(
            PlanetFactory __instance,
            int __result)
        {
            try
            {
                bool shouldMark = NoBeltCreationState.PasteOperationActive
                    ? NoBeltCreationState.PasteAllowed
                    : NoBeltCreationState.ManualNoBelt;
                if (!shouldMark)
                {
                    return;
                }

                if (!NoBeltPrebuildMark.TryGetValidPrebuild(__instance, __result, out PrebuildData[] pool))
                {
                    return;
                }

                ref PrebuildData created = ref pool[__result];
                PrefabDesc desc = LDB.models.Select(created.modelIndex)?.prefabDesc;
                if (desc == null || !desc.isInserter)
                {
                    return;
                }

                NoBeltPrebuildMark.ApplyMark(ref created);
            }
            catch (Exception ex)
            {
                NoBeltSorterPlugin.Log?.LogError($"分拣器 prebuild 打标异常：{ex}");
            }
        }
    }
}
