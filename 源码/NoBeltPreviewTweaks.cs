using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NoBeltSorter
{
    // 手动无带放置的提示面板与 R 反向处理。
    internal static partial class NoBeltPlacement
    {
        private static readonly Quaternion FlipY180 = Quaternion.Euler(0f, 180f, 0f);

        // 建筑-传送带按住 R 时，提示面板跟随完整反转后的真实状态：
        // 输入/输出颜色与文字、输入/输出传送带标记、位置1/位置2（原版据此绘制箭头）一起切换。
        private static void ReverseInserterTipDisplay(UIInserterBuildTip tip)
        {
            if (tip == null)
            {
                return;
            }

            bool input = tip.input;
            tip.input = tip.output;
            tip.output = input;

            bool inputBelt = tip.inputBelt;
            tip.inputBelt = tip.outputBelt;
            tip.outputBelt = inputBelt;

            Vector3 position1 = tip.position1;
            tip.position1 = tip.position2;
            tip.position2 = position1;
        }

        // 建筑-传送带按住 R 时，筛选列表要跟随反转后的真实取货来源。
        // 原版 DeterminePreviews 每帧都会按正向取货来源调用 SetOutputEntity；在调用前把来源
        // 重定向到反转后的取货来源，利用 SetOutputEntity 自身的去重，避免每帧重建筛选列表。
        [HarmonyPrefix]
        [HarmonyPatch(typeof(UIInserterBuildTip), nameof(UIInserterBuildTip.SetOutputEntity))]
        private static void SetOutputEntity_Prefix(ref int entityId)
        {
            // 当前无带目标不是两端建筑；两端同类时无需重定向筛选来源。
            if (!NoBeltState.ManualNoBeltActive)
            {
                return;
            }

            bool startIsBelt = NoBeltState.StartTargetIsBelt;
            bool endIsBelt = NoBeltState.CastTargetIsBelt;
            if (startIsBelt == endIsBelt || !NoBeltSorterPlugin.IsSnapKeyHeld())
            {
                return;
            }

            BuildTool_Inserter tool = NoBeltState.ActiveTool;
            PlayerController toolController = tool != null ? tool.controller : null;
            if (tool == null
                || !tool.active
                || toolController == null
                || toolController.cmd.stage != 1
                || !tool.waitForConfirm)
            {
                return;
            }

            List<BuildPreview> previews = tool.buildPreviews;
            if (previews == null || previews.Count == 0)
            {
                return;
            }

            BuildPreview bp = previews[0];
            if (bp == null)
            {
                return;
            }

            int inputObjId = bp.inputObjId;
            if (inputObjId == 0)
            {
                return;
            }

            int outputObjId = bp.outputObjId;
            if (outputObjId == 0)
            {
                return;
            }

            // 只重定向原版针对“正向取货来源”的调用。
            if (entityId != inputObjId)
            {
                return;
            }

            // 几何计算失败（网格/单元格/端点/切向无效等）时整体按“不反转”处理，
            // 因此这里也不重定向筛选列表，保持原版提示框和列表不变。
            NoBeltTargetKind startKind = startIsBelt ? NoBeltTargetKind.Belt : NoBeltTargetKind.Building;
            NoBeltTargetKind endKind = endIsBelt ? NoBeltTargetKind.Belt : NoBeltTargetKind.Building;
            bool snapToLanding = startIsBelt;
            PlanetGrid grid = tool.actionBuild?.planetAux?.mainGrid;
            if (!TryComputeCached(
                    bp,
                    startKind,
                    endKind,
                    snapToLanding,
                    grid,
                    out _,
                    out _,
                    out _,
                    out _))
            {
                return;
            }

            entityId = outputObjId;
        }

        // 同步原版分拣器筛选提示面板中的预览位置与方向。
        private static UIInserterBuildTip SyncInserterBuildTip(BuildPreview bp)
        {
            UIInserterBuildTip tip = UIRoot.instance?.uiGame?.inserterBuildTip;
            if (tip != null)
            {
                Vector3 lpos = bp.lpos;
                Vector3 lpos2 = bp.lpos2;
                tip.position1 = lpos;
                tip.position2 = lpos2;
                tip.position = (lpos + lpos2) * 0.5f;
                Vector3 direction = lpos2 - lpos;
                if (direction.sqrMagnitude > 1e-8f)
                {
                    tip.direction = direction.normalized;
                }
            }

            return tip;
        }

        // 建筑-传送带按住 R 时完整反转整个分拣器状态：交换输入/输出目标、目标槽位与 offset，
        // 并交换几何起终点 lpos/lpos2 与朝向 lrot/lrot2（各再乘 Y 轴 180°）；
        // 分拣器自身连接槽保持 inputToSlot=1、outputFromSlot=0。
        // 反转只在这里（正向选点与投影吸附结果写入 bp 之后）执行，鼠标选点顺序与吸附取点逻辑不变；
        // 反转后第二点成为分拣器输入/起点（position1/input 一侧）。
        private static void ReverseBuildingBeltPreview(BuildPreview bp)
        {
            int inputObjId = bp.inputObjId;
            bp.inputObjId = bp.outputObjId;
            bp.outputObjId = inputObjId;

            int inputFromSlot = bp.inputFromSlot;
            bp.inputFromSlot = bp.outputToSlot;
            bp.outputToSlot = inputFromSlot;

            int inputOffset = bp.inputOffset;
            bp.inputOffset = bp.outputOffset;
            bp.outputOffset = inputOffset;

            Vector3 lpos = bp.lpos;
            bp.lpos = bp.lpos2;
            bp.lpos2 = lpos;

            // 反向后的建筑端从“起点建筑”变成“落点建筑”（或反之），模型端点朝向按原版
            // 约定需要再乘一次 Y 轴 180°，否则底座/摆臂的朝向会与反向选择时不一致。
            Quaternion lrot = bp.lrot;
            bp.lrot = bp.lrot2 * FlipY180;
            bp.lrot2 = lrot * FlipY180;
        }
    }
}
