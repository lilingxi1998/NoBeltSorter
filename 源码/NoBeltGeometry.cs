using System.Runtime.CompilerServices;
using UnityEngine;

namespace NoBeltSorter
{
    internal enum NoBeltTargetKind
    {
        Invalid = 0,
        Belt = 1,
        Building = 2,
    }

    // 无带（NoBelt）模式下的纯几何计算：只依赖端点世界位姿、目标类型和本地网格尺寸。
    // 传送带-传送带固定为 1 格（l 由当前星球网格按位置/方向计算）；两端建筑组合直接走原版，不调用这里。
    // 建筑-传送带（含传送带-建筑）这里只算出以建筑端为锚点的 1l 参考端点，
    // 最终在 NoBeltPlacement.DeterminePreviews_Postfix 中按 active grid 取最近格点的沿力臂分量投影；
    // 默认槽位正交（沿原版经纬轴），不处理第三方建筑旋转。
    // 建筑-传送带的参考几何始终按正向（鼠标选点顺序）计算；按住 R 的完整反转在投影吸附写入 bp 之后由
    // NoBeltPreviewTweaks 执行，因此吸附仍以正向物理端为准。
    internal static class NoBeltGeometry
    {
        private const float MinVectorSqr = 1e-8f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static NoBeltTargetKind Classify(bool isBelt, int slotCount)
        {
            if (isBelt)
            {
                return NoBeltTargetKind.Belt;
            }

            if (slotCount > 0)
            {
                return NoBeltTargetKind.Building;
            }

            return NoBeltTargetKind.Invalid;
        }

        private static Vector3 SurfaceTangent(Vector3 fromN, Vector3 toN, Quaternion fallbackRot)
        {
            // 先取 from -> to 方向在 fromN 切平面上的投影。
            Vector3 d = toN - fromN;
            Vector3 t = d - fromN * Vector3.Dot(d, fromN);
            Vector3 n;
            if (TryNormalize(t, out n))
            {
                return n;
            }

            // 端点在球面上方向重合（或过近）时，退到外部给定方向。
            Vector3 fallbackDirection = fallbackRot * Vector3.forward;
            Vector3 f = fallbackDirection - fromN * Vector3.Dot(fallbackDirection, fromN);
            if (TryNormalize(f, out n))
            {
                return n;
            }

            // 最后用与 fromN 垂直的轴向兜底，保证始终返回非零单位向量。
            Vector3 c = Vector3.Cross(fromN, Vector3.right);
            if (TryNormalize(c, out n))
            {
                return n;
            }

            c = Vector3.Cross(fromN, Vector3.forward);
            if (TryNormalize(c, out n))
            {
                return n;
            }

            return Vector3.right;
        }

        internal static bool TryCompute(
            Vector3 aPos, Quaternion aRot,
            Vector3 bPos, Quaternion bRot,
            NoBeltTargetKind aKind, NoBeltTargetKind bKind,
            bool snapToLanding,
            PlanetGrid grid,
            out Vector3 basePos, out Vector3 armPos,
            out Quaternion baseRot, out Quaternion armRot)
        {
            // snapToLanding=true 锚定落点 b；false 锚定起点 a。
            // 锚定建筑时使用建筑槽位朝向；锚定传送带时使用到另一端的球面测地线切向。
            if (snapToLanding)
            {
                if (bKind == NoBeltTargetKind.Building)
                {
                    return TryAnchorAtBuilding(bPos, bRot, false, grid, out basePos, out armPos, out baseRot, out armRot);
                }

                return TryAnchorAtBelt(bPos, aPos, bRot, false, grid, out basePos, out armPos, out baseRot, out armRot);
            }

            if (aKind == NoBeltTargetKind.Building)
            {
                return TryAnchorAtBuilding(aPos, aRot, true, grid, out basePos, out armPos, out baseRot, out armRot);
            }

            return TryAnchorAtBelt(aPos, bPos, aRot, true, grid, out basePos, out armPos, out baseRot, out armRot);
        }

        private static bool TryAnchorAtBuilding(
            Vector3 anchorPos,
            Quaternion anchorRot,
            bool anchorIsBase,
            PlanetGrid grid,
            out Vector3 basePos,
            out Vector3 armPos,
            out Quaternion baseRot,
            out Quaternion armRot)
        {
            basePos = default;
            armPos = default;
            baseRot = default;
            armRot = default;

            Vector3 forward = anchorRot * Vector3.forward;
            if (!TryGetLength(grid, anchorPos, forward, out float length))
            {
                return false;
            }

            if (anchorIsBase)
            {
                basePos = anchorPos;
                armPos = anchorPos + forward * length;
            }
            else
            {
                armPos = anchorPos;
                basePos = anchorPos - forward * length;
            }

            baseRot = anchorRot;
            armRot = anchorRot;
            return true;
        }

        private static bool TryAnchorAtBelt(
            Vector3 anchorPos,
            Vector3 otherPos,
            Quaternion fallbackRot,
            bool anchorIsBase,
            PlanetGrid grid,
            out Vector3 basePos,
            out Vector3 armPos,
            out Quaternion baseRot,
            out Quaternion armRot)
        {
            basePos = default;
            armPos = default;
            baseRot = default;
            armRot = default;

            if (!TryNormalize(anchorPos, out Vector3 anchorUp)
                || !TryNormalize(otherPos, out Vector3 otherUp))
            {
                return false;
            }

            Vector3 tangent = SurfaceTangent(anchorUp, otherUp, fallbackRot);
            Quaternion rot = Quaternion.LookRotation(anchorIsBase ? tangent : -tangent, anchorUp);
            if (!IsFinite(rot))
            {
                return false;
            }

            if (!TryGetLength(grid, anchorPos, tangent, out float length))
            {
                return false;
            }

            if (anchorIsBase)
            {
                basePos = anchorPos;
                armPos = anchorPos + tangent * length;
            }
            else
            {
                armPos = anchorPos;
                basePos = anchorPos + tangent * length;
            }

            baseRot = rot;
            armRot = rot;
            return true;
        }

        private static bool TryGetLength(
            PlanetGrid grid, Vector3 position, Vector3 direction, out float length)
        {
            length = 0f;
            if (grid == null)
            {
                return false;
            }

            float cell = grid.CalcLocalGridSize(position, direction);
            if (!IsFinite(cell) || cell <= 0f)
            {
                return false;
            }

            length = cell;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsFinite(Quaternion q)
        {
            return IsFinite(q.x) && IsFinite(q.y) && IsFinite(q.z) && IsFinite(q.w);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryNormalize(Vector3 v, out Vector3 normalized)
        {
            float sq = v.sqrMagnitude;
            if (!IsFinite(sq) || sq <= MinVectorSqr)
            {
                normalized = default;
                return false;
            }

            normalized = v / Mathf.Sqrt(sq);
            return true;
        }
    }
}
