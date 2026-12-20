using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NoBeltSorter
{
    // 手动无带放置的建筑槽位鼠标选择。
    internal static partial class NoBeltPlacement
    {
        [ThreadStatic]
        private static bool _suppressGetLocalSlotsPostfix;

        private static readonly Vector3 SlotHitExtents = new Vector3(0.55f, 0.55f, 0.55f);

        private struct PointerSlotCache
        {
            internal bool Valid;
            internal int ObjId;
            internal Pose[] Slots;
            internal Vector3 BuildingPos;
            internal Quaternion BuildingRot;
            internal Vector3 RayOrigin;
            internal Vector3 RayDirection;
            internal int Result;
        }

        private static PointerSlotCache _pointerSlotCache;

        // 取原版槽位数量时临时屏蔽本插件的 GetLocalSlots 后置，避免重入和重复选槽。
        private static int GetLocalSlotCount(BuildTool tool, int objId)
        {
            if (tool == null)
            {
                return 0;
            }

            bool previous = _suppressGetLocalSlotsPostfix;
            _suppressGetLocalSlotsPostfix = true;
            try
            {
                Pose[] slots = tool.GetLocalSlots(objId);
                return slots == null ? 0 : slots.Length;
            }
            finally
            {
                _suppressGetLocalSlotsPostfix = previous;
            }
        }

        // 传送带-建筑、落点是建筑时：用鼠标射线在槽位位置附近命中/选择槽位，
        // 只把这一个槽位交给原版选择流程。建筑作为起点仍使用原版选槽。
        [HarmonyPostfix]
        [HarmonyPatch(typeof(BuildTool), nameof(BuildTool.GetLocalSlots))]
        private static void GetLocalSlots_Postfix(BuildTool __instance, int objId, ref Pose[] __result)
        {
            if (_suppressGetLocalSlotsPostfix
                || !NoBeltState.ManualNoBeltActive)
            {
                return;
            }

            int buildingTargetObjId = NoBeltState.BuildingTargetObjId;
            if (objId != buildingTargetObjId)
            {
                return;
            }

            Pose[] result = __result;
            if (result == null)
            {
                return;
            }

            BuildTool_Inserter inserter = __instance as BuildTool_Inserter;
            if (inserter == null)
            {
                return;
            }

            int slotCount = result.Length;
            NoBeltState.ObservedSlotCount = slotCount;
            if (slotCount <= 1
                || objId != inserter.castObjectId
                || !IsBuildingSlotTarget(__instance, objId))
            {
                return;
            }

            int slotIndex = FindPointerSlot(__instance, objId, result);
            if (slotIndex < 0)
            {
                return;
            }

            NoBeltState.PointerSlotActive = true;
            NoBeltState.PointerSlotObjId = objId;
            NoBeltState.PointerSlotIndex = slotIndex;
            __result = new[] { __result[slotIndex] };
        }

        // 原版 DeterminePreviews 取槽位时已经算过建筑端槽位数量；同帧优先复用，避免重复调用 GetLocalSlots。
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetCachedSlotCount(BuildTool tool, int objId)
        {
            if (objId == NoBeltState.BuildingTargetObjId)
            {
                int observedSlotCount = NoBeltState.ObservedSlotCount;
                if (observedSlotCount >= 0)
                {
                    return observedSlotCount;
                }
            }

            return GetLocalSlotCount(tool, objId);
        }

        private static int FindPointerSlot(BuildTool tool, int objId, Pose[] slots)
        {
            Ray ray = tool.mouseRay;
            Vector3 direction = ray.direction;
            if (direction.sqrMagnitude < 1e-8f)
            {
                return -1;
            }

            direction.Normalize();
            Pose buildingPose = tool.GetObjectPose(objId);
            Vector3 rayOrigin = ray.origin;
            ref PointerSlotCache cache = ref _pointerSlotCache;
            if (cache.Valid
                && cache.ObjId == objId
                && object.ReferenceEquals(cache.Slots, slots)
                && cache.BuildingPos.Equals(buildingPose.position)
                && cache.BuildingRot.Equals(buildingPose.rotation)
                && cache.RayOrigin.Equals(rayOrigin)
                && cache.RayDirection.Equals(direction))
            {
                return cache.Result;
            }

            int bestHit = -1;
            float bestHitDistance = float.MaxValue;
            int bestRaySlot = -1;
            float bestRayDistance = float.MaxValue;
            int slotCount = slots.Length;

            for (int i = 0; i < slotCount; i++)
            {
                Pose slotPose = slots[i].GetTransformedBy(buildingPose);

                if (Phys.RayCastOBB(
                        rayOrigin,
                        direction,
                        200f,
                        SlotHitExtents,
                        slotPose.position,
                        slotPose.rotation,
                        out RCHCPU hit)
                    && hit.dist < bestHitDistance)
                {
                    bestHitDistance = hit.dist;
                    bestHit = i;
                }

                // 一旦已有槽位命中 OBB，最终结果就只可能是某个 OBB 命中，
                // 不再需要为剩余槽位计算“最近射线槽位”兜底。
                if (bestHit >= 0)
                {
                    continue;
                }

                Vector3 toSlot = slotPose.position - rayOrigin;
                float along = Vector3.Dot(toSlot, direction);
                if (along <= 0f)
                {
                    continue;
                }

                float distance = (toSlot - direction * along).sqrMagnitude;
                if (distance < bestRayDistance)
                {
                    bestRayDistance = distance;
                    bestRaySlot = i;
                }
            }

            int result = bestHit >= 0 ? bestHit : bestRaySlot;
            _pointerSlotCache = new PointerSlotCache
            {
                Valid = true,
                ObjId = objId,
                Slots = slots,
                BuildingPos = buildingPose.position,
                BuildingRot = buildingPose.rotation,
                RayOrigin = rayOrigin,
                RayDirection = direction,
                Result = result,
            };
            return result;
        }

        private static bool IsBuildingSlotTarget(BuildTool tool, int objId)
        {
            if (tool == null || objId == 0)
            {
                return false;
            }

            PrefabDesc desc = tool.GetPrefabDesc(objId);
            if (desc == null || desc.isBelt || desc.isInserter)
            {
                return false;
            }

            Pose[] slotPoses = desc.slotPoses;
            return slotPoses != null && slotPoses.Length > 0;
        }
    }
}
