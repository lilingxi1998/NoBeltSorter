using System;
using System.Collections.Generic;
using HarmonyLib;

namespace NoBeltSorter
{
    // 标记随待建造对象的 content 存档，不占用过滤器等游戏字段。复制蓝图时剥离，建造时读取。
    internal static class NoBeltPrebuildMark
    {
        internal const string Token = "NoBeltSorter:NoBeltPrebuild:1";

        private const char Separator = '|';

        // 按子串匹配，不要求 Token 两侧存在分隔符；剥离时也遵循同一规则。
        internal static bool HasMark(string content)
        {
            return !string.IsNullOrEmpty(content)
                && content.IndexOf(Token, StringComparison.Ordinal) >= 0;
        }

        // 给分拣器 prebuild 追加标记；调用方负责确认是分拣器，已经带标记时保持原样。
        internal static void ApplyMark(ref PrebuildData prebuild)
        {
            try
            {
                string content = prebuild.content;
                if (HasMark(content))
                {
                    return;
                }

                prebuild.content = AppendMark(content);
            }
            catch (Exception ex)
            {
                NoBeltSorterPlugin.Log?.LogError($"NoBeltSorter: prebuild 打标异常：{ex}");
            }
        }

        // 纯字符串移除：没有 Token 时原样返回（包括 null）；移除后没有其他内容时返回空串。
        internal static string StripMark(string content)
        {
            if (string.IsNullOrEmpty(content))
            {
                return content;
            }

            string result = content;
            int tokenLength = Token.Length;
            int index = result.IndexOf(Token, StringComparison.Ordinal);
            while (index >= 0)
            {
                int resultLength = result.Length;
                int tokenEnd = index + tokenLength;
                bool leftSeparator = index > 0 && result[index - 1] == Separator;
                bool rightSeparator = tokenEnd < resultLength && result[tokenEnd] == Separator;

                int cutStart;
                int cutLength;
                if (leftSeparator && (rightSeparator || tokenEnd == resultLength))
                {
                    // Token 是独立片段（或在末尾）：删掉前面的 '|' 和 Token，后面的 '|' 留给相邻片段。
                    cutStart = index - 1;
                    cutLength = tokenEnd - cutStart;
                }
                else if (rightSeparator)
                {
                    // Token 在开头（或左侧不是分隔符）且后面紧跟 '|'：删掉 Token 和后面的 '|'。
                    cutStart = index;
                    cutLength = tokenEnd + 1 - index;
                }
                else
                {
                    // 右侧还有非分隔符文本时，即使左侧有 '|' 也要留给剩余文本。
                    cutStart = index;
                    cutLength = tokenLength;
                }

                result = result.Remove(cutStart, cutLength);
                // 删除后两侧文本可能拼成新的 Token，仍从头查找。
                index = result.IndexOf(Token, StringComparison.Ordinal);
            }

            return result;
        }

        private static string AppendMark(string content)
        {
            if (string.IsNullOrEmpty(content))
            {
                return Token;
            }

            return content[content.Length - 1] == Separator
                ? content + Token
                : content + Separator + Token;
        }

        // 池中可能有空槽，读写标记前都要核对槽位 ID。
        internal static bool TryGetValidPrebuild(PlanetFactory factory, int prebuildId, out PrebuildData[] pool)
        {
            pool = factory != null ? factory.prebuildPool : null;
            return pool != null
                && prebuildId > 0
                && prebuildId < pool.Length
                && pool[prebuildId].id == prebuildId;
        }
    }

    // OnInserterBuilt 执行时待建造对象已被删除，必须在 BuildFinally 前缀中先保存标记。
    [HarmonyPatch]
    internal static class NoBeltBuildMarkPatches
    {
        // 保存工厂引用，避免其他工厂的回调误用当前标记。
        private struct BuildFrame
        {
            internal PlanetFactory Factory;
            internal bool Marked;
        }

        // 按线程隔离嵌套建造。仅在压栈成功后设置 __state，防止 finalizer 误弹外层帧。
        [ThreadStatic]
        private static Stack<BuildFrame> _frames;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.BuildFinally))]
        private static bool BuildFinally_Prefix(PlanetFactory __instance, int prebuildId, out bool __state)
        {
            __state = false;
            bool marked = false;
            try
            {
                if (NoBeltPrebuildMark.TryGetValidPrebuild(__instance, prebuildId, out PrebuildData[] pool))
                {
                    marked = NoBeltPrebuildMark.HasMark(pool[prebuildId].content);
                }
            }
            catch (Exception ex)
            {
                marked = false;
                NoBeltSorterPlugin.Log?.LogError($"NoBeltSorter: 读取待建造 prebuild 标记异常：{ex}");
            }

            try
            {
                Stack<BuildFrame> frames = _frames;
                if (frames == null)
                {
                    frames = new Stack<BuildFrame>();
                    _frames = frames;
                }

                // 未打标的建造也要压栈，遮住外层可能存在的标记。
                frames.Push(new BuildFrame
                {
                    Factory = __instance,
                    Marked = marked,
                });
                __state = true;
            }
            catch (Exception ex)
            {
                NoBeltSorterPlugin.Log?.LogError($"NoBeltSorter: 压入待建造 prebuild 上下文异常：{ex}");
            }

            return true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.BuildFinally))]
        private static Exception BuildFinally_Finalizer(Exception __exception, bool __state)
        {
            if (__state)
            {
                try
                {
                    Stack<BuildFrame> frames = _frames;
                    if (frames != null && frames.Count > 0)
                    {
                        // Pop 释放帧中的工厂引用，保留空栈供下次建造复用。
                        frames.Pop();
                    }
                }
                catch (Exception ex)
                {
                    NoBeltSorterPlugin.Log?.LogError($"NoBeltSorter: 弹出待建造 prebuild 上下文异常：{ex}");
                }
            }

            // 原样返回异常：本 finalizer 只负责清理状态，不吞掉 BuildFinally 的异常。
            return __exception;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.OnInserterBuilt))]
        private static bool OnInserterBuilt_Prefix(PlanetFactory __instance, int entityId)
        {
            try
            {
                Stack<BuildFrame> frames = _frames;
                if (frames == null || frames.Count == 0)
                {
                    return true;
                }

                BuildFrame frame = frames.Peek();
                if (!frame.Marked || !ReferenceEquals(frame.Factory, __instance))
                {
                    return true;
                }

                // 栈顶是本次 BuildFinally 的带标记建造；再确认实体有效且确实是分拣器，
                // 避免嵌套/异常路径下错误跳过原版逻辑。
                if (entityId <= 0)
                {
                    return true;
                }

                EntityData[] entityPool = __instance.entityPool;
                if (entityId >= entityPool.Length
                    || entityPool[entityId].inserterId <= 0)
                {
                    return true;
                }

                // 跳过原版 OnInserterBuilt：无带分拣器的逻辑目标可能离摆臂很远，
                // 原版会因传送带目标距离过远而清除连接；带标记的 prebuild 不应被这样断连。
                return false;
            }
            catch (Exception ex)
            {
                NoBeltSorterPlugin.Log?.LogError($"NoBeltSorter: 判断 OnInserterBuilt 是否跳过异常：{ex}");
                return true;
            }
        }
    }
}
