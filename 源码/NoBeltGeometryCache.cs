using UnityEngine;

namespace NoBeltSorter
{
    internal static partial class NoBeltPlacement
    {
        private struct ForwardGeometryCache
        {
            internal bool Valid;
            internal NoBeltTargetKind StartKind;
            internal NoBeltTargetKind EndKind;
            internal bool SnapToLanding;
            internal PlanetGrid Grid;
            internal Vector3 Lpos;
            internal Quaternion Lrot;
            internal Vector3 Lpos2;
            internal Quaternion Lrot2;
            internal bool Result;
            internal Vector3 BasePos;
            internal Vector3 ArmPos;
            internal Quaternion BaseRot;
            internal Quaternion ArmRot;
        }

        private static ForwardGeometryCache _forwardGeometryCache;

        // 几何只依赖端点位姿、目标和网格；鼠标/目标未变化时直接复用上一帧结果。
        private static bool TryComputeCached(
            BuildPreview bp,
            NoBeltTargetKind startKind,
            NoBeltTargetKind endKind,
            bool snapToLanding,
            PlanetGrid grid,
            out Vector3 basePos,
            out Vector3 armPos,
            out Quaternion baseRot,
            out Quaternion armRot)
        {
            ref ForwardGeometryCache cache = ref _forwardGeometryCache;
            // 建筑锚点只依赖自身位姿；传送带锚点还需要另一端的位置来确定测地线切向。
            bool hit;
            if (!cache.Valid
                || cache.SnapToLanding != snapToLanding
                || !object.ReferenceEquals(cache.Grid, grid))
            {
                hit = false;
            }
            else if (snapToLanding)
            {
                if (cache.EndKind != endKind || !cache.Lpos2.Equals(bp.lpos2))
                {
                    hit = false;
                }
                else if (endKind == NoBeltTargetKind.Building)
                {
                    hit = cache.Lrot2.Equals(bp.lrot2);
                }
                else
                {
                    hit = cache.Lrot2.Equals(bp.lrot2) && cache.Lpos.Equals(bp.lpos);
                }
            }
            else if (cache.StartKind != startKind
                || !cache.Lpos.Equals(bp.lpos)
                || !cache.Lrot.Equals(bp.lrot))
            {
                hit = false;
            }
            else if (startKind == NoBeltTargetKind.Building)
            {
                hit = true;
            }
            else
            {
                hit = cache.Lpos2.Equals(bp.lpos2);
            }

            if (hit)
            {
                basePos = cache.BasePos;
                armPos = cache.ArmPos;
                baseRot = cache.BaseRot;
                armRot = cache.ArmRot;
                return cache.Result;
            }

            Vector3 lpos = bp.lpos;
            Quaternion lrot = bp.lrot;
            Vector3 lpos2 = bp.lpos2;
            Quaternion lrot2 = bp.lrot2;
            bool result = NoBeltGeometry.TryCompute(
                lpos,
                lrot,
                lpos2,
                lrot2,
                startKind,
                endKind,
                snapToLanding,
                grid,
                out basePos,
                out armPos,
                out baseRot,
                out armRot);
            _forwardGeometryCache = new ForwardGeometryCache
            {
                Valid = true,
                StartKind = startKind,
                EndKind = endKind,
                SnapToLanding = snapToLanding,
                Grid = grid,
                Lpos = lpos,
                Lrot = lrot,
                Lpos2 = lpos2,
                Lrot2 = lrot2,
                Result = result,
                BasePos = basePos,
                ArmPos = armPos,
                BaseRot = baseRot,
                ArmRot = armRot,
            };
            return result;
        }
    }
}
