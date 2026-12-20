using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NoBeltSorter
{
    // 当前分拣器放置方式的状态。配置开关只在“选中新分拣器”时锁存，铺设中不再读取配置。
    internal static class NoBeltState
    {
        internal static bool PlacementUsesNoBelt;
        // 当前这一帧的实际手动无带状态：已锁存无带且当前目标对不是两端建筑。
        // 两端建筑直接按原版逻辑处理，不进入任何手动无带处理。
        internal static bool ManualNoBeltActive;
        internal static int LatchedItemId;
        internal static bool RKeyEffective;
        internal static bool IsBuildingBeltPair;
        internal static bool IsBeltBeltPair;
        // 传送带-建筑时，鼠标在落点建筑上选中的槽位（原始槽位下标）。
        internal static bool PointerSlotActive;
        internal static int PointerSlotObjId;
        internal static int PointerSlotIndex = -1;
        // DeterminePreviews 前缀确定的建筑端点；GetLocalSlots 后置借此记录原版算出的槽位数量。
        internal static int BuildingTargetObjId;
        internal static int ObservedSlotCount = -1;
        // 本帧已由前缀判定过的两端目标类型，供同帧各补丁复用。
        internal static bool StartTargetIsBelt;
        internal static bool CastTargetIsBelt;
        internal static BuildTool_Inserter ActiveTool;

        internal static void ClearPointerSlot()
        {
            PointerSlotActive = false;
            PointerSlotObjId = 0;
            PointerSlotIndex = -1;
        }

        internal static void ResetPlacement()
        {
            PlacementUsesNoBelt = false;
            ManualNoBeltActive = false;
            LatchedItemId = 0;
            RKeyEffective = false;
            IsBuildingBeltPair = false;
            IsBeltBeltPair = false;
            BuildingTargetObjId = 0;
            ObservedSlotCount = -1;
            StartTargetIsBelt = false;
            CastTargetIsBelt = false;
            ActiveTool = null;
            ClearPointerSlot();
        }
    }

    // 无带分拣器手动放置：复用原版目标选择，只改写预览几何和固定长度参数。
    [HarmonyPatch]
    internal static partial class NoBeltPlacement
    {
        // 选中新的分拣器时锁存配置。铺设过程中配置变化不会改变当前方式。
        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_Inserter), nameof(BuildTool_Inserter.UpdateHandItem))]
        private static void UpdateHandItem_Postfix(BuildTool_Inserter __instance, bool __result)
        {
            if (!__result)
            {
                NoBeltState.ResetPlacement();
                return;
            }

            ItemProto handItem = __instance.handItem;
            PrefabDesc handPrefabDesc = __instance.handPrefabDesc;
            if (handItem == null
                || handPrefabDesc == null
                || !handPrefabDesc.isInserter)
            {
                NoBeltState.ResetPlacement();
                return;
            }

            int itemId = handItem.ID;
            if (itemId == NoBeltState.LatchedItemId)
            {
                return;
            }

            NoBeltState.LatchedItemId = itemId;
            var config = NoBeltSorterPlugin.NoBeltManualEnabledConfig;
            NoBeltState.PlacementUsesNoBelt = config != null && config.Value;
            NoBeltState.RKeyEffective = false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_Inserter), "_OnOpen")]
        private static void OnOpen_Postfix()
        {
            NoBeltState.ResetPlacement();
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_Inserter), "_OnClose")]
        private static void OnClose_Postfix()
        {
            NoBeltState.ResetPlacement();
        }

        // 等价于 BuildPreview.SetOneParameter(1)，但参数数组长度为 1 时不再整段 Array.Clear。
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ForceOneParameter(BuildPreview bp)
        {
            bp.paramCount = 1;
            int[] parameters = bp.parameters;
            int parameterCount = parameters?.Length ?? 0;
            if (parameterCount == 0)
            {
                bp.parameters = new[] { 1 };
                return;
            }

            parameters[0] = 1;
            if (parameterCount > 1)
            {
                System.Array.Clear(parameters, 1, parameterCount - 1);
            }
        }

        // 每帧进入原版 DeterminePreviews 前清理鼠标选槽结果并判定是否启用手动无带。
        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildTool_Inserter), nameof(BuildTool_Inserter.DeterminePreviews))]
        private static void DeterminePreviews_Prefix(BuildTool_Inserter __instance)
        {
            // 仅在第二阶段（已选起点、正在选择落点）且目标对不是两端建筑时激活。
            NoBeltState.ActiveTool = null;
            NoBeltState.ManualNoBeltActive = false;
            if (!NoBeltState.PlacementUsesNoBelt)
            {
                return;
            }

            PlayerController controller = __instance.controller;
            if (controller == null || controller.cmd.stage != 1)
            {
                return;
            }

            NoBeltState.ClearPointerSlot();
            NoBeltState.BuildingTargetObjId = 0;
            NoBeltState.ObservedSlotCount = -1;
            NoBeltState.StartTargetIsBelt = false;
            NoBeltState.CastTargetIsBelt = false;

            int startObjId = __instance.startObjectId;
            int castObjId = __instance.castObjectId;
            if (startObjId != 0 && castObjId != 0)
            {
                bool startIsBelt = __instance.ObjectIsBelt(startObjId);
                bool castIsBelt = __instance.ObjectIsBelt(castObjId);
                NoBeltState.StartTargetIsBelt = startIsBelt;
                NoBeltState.CastTargetIsBelt = castIsBelt;
                if (!startIsBelt && !castIsBelt)
                {
                    return;
                }

                NoBeltState.BuildingTargetObjId = !startIsBelt ? startObjId
                    : !castIsBelt ? castObjId
                    : 0;
            }

            NoBeltState.ActiveTool = __instance;
            NoBeltState.ManualNoBeltActive = true;
        }

        // 原版选槽后先按正向计算并吸附，最后才按键反转，避免切换方向时物理端点漂移。
        [HarmonyAfter("starfi5h.plugin.BuildToolOpt")]
        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_Inserter), nameof(BuildTool_Inserter.DeterminePreviews))]
        private static void DeterminePreviews_Postfix(BuildTool_Inserter __instance)
        {
            NoBeltState.IsBuildingBeltPair = false;
            NoBeltState.IsBeltBeltPair = false;
            NoBeltState.RKeyEffective = false;
            if (!NoBeltState.ManualNoBeltActive)
            {
                return;
            }

            // 原版没有选出任何有效端点对时不改写预览，避免沿用模板预览中的旧目标字段。
            if (!__instance.waitForConfirm)
            {
                return;
            }

            List<BuildPreview> previews = __instance.buildPreviews;
            if (previews == null || previews.Count == 0)
            {
                return;
            }

            BuildPreview bp = previews[0];
            int inputObjId = bp.inputObjId;
            int outputObjId = bp.outputObjId;
            if (inputObjId == 0 || outputObjId == 0)
            {
                return;
            }

            // 落点建筑只暴露鼠标选中的槽位，游戏选出的过滤下标 0 需要映射回原始槽位。
            bool pointerSlotActive = NoBeltState.PointerSlotActive;
            int pointerSlotObjId = pointerSlotActive ? NoBeltState.PointerSlotObjId : 0;
            if (pointerSlotActive)
            {
                int pointerSlotIndex = NoBeltState.PointerSlotIndex;
                if (inputObjId == pointerSlotObjId)
                {
                    bp.inputFromSlot = pointerSlotIndex;
                }

                if (outputObjId == pointerSlotObjId)
                {
                    bp.outputToSlot = pointerSlotIndex;
                }
            }

            // 原版预览的起点/落点类型取自 startObjectId/castObjectId，且只在两端都是
            // 传送带时交换起落对象，类型不变，因此可直接复用前缀缓存的类型。
            bool startIsBelt = NoBeltState.StartTargetIsBelt;
            bool endIsBelt = NoBeltState.CastTargetIsBelt;
            int startSlots = startIsBelt ? 1 : GetCachedSlotCount(__instance, inputObjId);
            int endSlots = endIsBelt
                || (pointerSlotActive && pointerSlotObjId == outputObjId)
                ? 1
                : GetCachedSlotCount(__instance, outputObjId);
            NoBeltTargetKind startKind = NoBeltGeometry.Classify(startIsBelt, startSlots);
            NoBeltTargetKind endKind = NoBeltGeometry.Classify(endIsBelt, endSlots);
            if (startKind == NoBeltTargetKind.Invalid || endKind == NoBeltTargetKind.Invalid)
            {
                return;
            }

            bool snapKeyHeld = NoBeltSorterPlugin.IsSnapKeyHeld();
            NoBeltState.IsBuildingBeltPair =
                (startKind == NoBeltTargetKind.Building && endKind == NoBeltTargetKind.Belt)
                || (startKind == NoBeltTargetKind.Belt && endKind == NoBeltTargetKind.Building);
            NoBeltState.IsBeltBeltPair =
                startKind == NoBeltTargetKind.Belt && endKind == NoBeltTargetKind.Belt;

            // 两端都是传送带时默认锚定起点（按住 R 临时锚定终点）；建筑-传送带锚定建筑端。
            bool snapToLanding = NoBeltState.IsBeltBeltPair
                ? snapKeyHeld
                : startKind == NoBeltTargetKind.Belt;

            // bp.lrot2 已经是 endPose.rotation * Euler(0,180)，正好是几何模块需要的 bRot。
            PlanetAuxData planetAux = __instance.actionBuild?.planetAux;
            PlanetGrid grid = planetAux?.mainGrid;
            if (!TryComputeCached(
                    bp,
                    startKind,
                    endKind,
                    snapToLanding,
                    grid,
                    out Vector3 basePos,
                    out Vector3 armPos,
                    out Quaternion baseRot,
                    out Quaternion armRot))
            {
                return;
            }

            // 只修改本帧的副本，缓存始终保存未吸附的参考几何。
            if (NoBeltState.IsBuildingBeltPair
                && planetAux?.customGrids != null
                && planetAux.activeGrid != null)
            {
                SnapBeltEndpoint(planetAux, startKind, ref basePos, ref armPos);
            }

            bp.lpos = basePos;
            bp.lrot = baseRot;
            bp.lpos2 = armPos;
            bp.lrot2 = armRot;
            ForceOneParameter(bp);
            bp.condition = EBuildCondition.Ok;
            // 短几何的碰撞盒位于建筑槽位附近，而原版 inserter 预览的 genNearColliderArea2 为 0，
            // 只会在鼠标目标附近生成建造碰撞体；目标较远时槽位附近的碰撞体会缺失，导致漏判碰撞。
            // 恢复有效的近邻碰撞区域，让 UpdateCollidersForCursor 以短几何位置生成碰撞体。
            bp.genNearColliderArea2 = 200f;
            NoBeltState.RKeyEffective = true;

            bool buildingBeltReverse = NoBeltState.IsBuildingBeltPair && snapKeyHeld;
            UIInserterBuildTip tip = SyncInserterBuildTip(bp);
            if (buildingBeltReverse)
            {
                ReverseInserterTipDisplay(tip);
                ReverseBuildingBeltPreview(bp);
            }
        }

        // 只取格点沿力臂的分量，防止横向偏斜。用建筑端半径保持高度，长度是否合法由原版判定。
        private static void SnapBeltEndpoint(
            PlanetAuxData planetAux, NoBeltTargetKind startKind, ref Vector3 basePos, ref Vector3 armPos)
        {
            bool buildingAtBase = startKind == NoBeltTargetKind.Building;
            Vector3 anchorPos = buildingAtBase ? basePos : armPos;
            Vector3 far = buildingAtBase ? armPos : basePos;
            Vector3 armDir = (far - anchorPos).normalized;
            float anchorRadius = anchorPos.magnitude;
            Vector3 gridPoint = planetAux.RawSnap(far) * anchorRadius;
            float along = Vector3.Dot(gridPoint - anchorPos, armDir);
            Vector3 snapped = (anchorPos + armDir * along).normalized * anchorRadius;
            if (buildingAtBase)
            {
                armPos = snapped;
            }
            else
            {
                basePos = snapped;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool_Inserter), nameof(BuildTool_Inserter.CheckBuildConditions))]
        private static void CheckBuildConditions_Postfix(BuildTool_Inserter __instance)
        {
            if (!NoBeltState.ManualNoBeltActive)
            {
                return;
            }

            List<BuildPreview> previews = __instance.buildPreviews;
            if (previews == null || previews.Count == 0)
            {
                return;
            }

            BuildPreview bp = previews[0];
            if (bp.inputObjId == 0 || bp.outputObjId == 0)
            {
                return;
            }

            ForceOneParameter(bp);
            UIGame uiGame = UIRoot.instance?.uiGame;
            UIInserterBuildTip inserterBuildTip = uiGame != null ? uiGame.inserterBuildTip : null;
            if (inserterBuildTip != null)
            {
                inserterBuildTip.gridLen = 1;
            }
        }
    }
}
