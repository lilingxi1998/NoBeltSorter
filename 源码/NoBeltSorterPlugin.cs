using System;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using CommonAPI;
using CommonAPI.Systems;
using HarmonyLib;
using UnityEngine;
using UXAssist.Common;
using UXAssist.UI;

namespace NoBeltSorter
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    [BepInProcess("DSPGAME.exe")]
    [BepInDependency("dsp.common-api.CommonAPI", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(UXAssist.PluginInfo.PLUGIN_GUID)]
    [CommonAPISubmoduleDependency(new[] { "CustomKeyBindSystem" })]
    public class NoBeltSorterPlugin : BaseUnityPlugin
    {
        public const string MOD_GUID = "lilingxi1998.plugin.NoBeltSorter";
        public const string MOD_NAME = "NoBeltSorter";
        public const string MOD_VERSION = "1.0.0";

        private const string MenuLabelKey = "no-belt-build-enhanced";
        private const string NoBeltManualLabelKey = "no-belt-manual-build";
        private const string NoBeltBlueprintLabelKey = "no-belt-blueprint-operation";

        // 快捷键名称；游戏按键设置显示 ("KEY" + name).Translate()。
        private const string SnapKeyName = "NoBeltSorterSnapTarget";
        internal const string SnapTipKey = "no-belt-snap-tip";
        internal const string NoBeltTipKey = "no-belt-belt-tip";
        internal const string NoBeltReverseTipKey = "no-belt-reverse-tip";

        internal static ConfigEntry<bool> NoBeltManualEnabledConfig;
        internal static ConfigEntry<bool> NoBeltBlueprintEnabledConfig;
        internal static PressKeyBind SnapKey;
        internal static UIKeyTipNode SnapTip;
        internal static ManualLogSource Log;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            NoBeltState.ResetPlacement();

            BindConfiguration();
            RegisterTranslations();
            MyConfigWindow.OnUICreated += CreateUI;
            RegisterSnapKey();
            InstallPatches();
        }

        private void BindConfiguration()
        {
            const string noBelt = "NoBeltSorter";
            const string manual = "ManualEnabled";
            const string blueprint = "BlueprintEnabled";

            NoBeltManualEnabledConfig = Config.Bind(
                noBelt, manual, false, "手动建造时生成无带分拣器。");
            NoBeltManualEnabledConfig.SettingChanged += OnNoBeltManualEnabledChanged;
            NoBeltBlueprintEnabledConfig = Config.Bind(
                noBelt, blueprint, false, "蓝图复制粘贴时保留无带分拣器。");
            NoBeltBlueprintEnabledConfig.SettingChanged += OnNoBeltBlueprintEnabledChanged;
        }

        private static void RegisterTranslations()
        {
            static void Add(string key, string text) => I18N.Add(key, text, text);

            I18N.Init();
            Add(MenuLabelKey, "无带分拣器");
            Add(NoBeltManualLabelKey, "手动建造时生成无带分拣器");
            Add(NoBeltBlueprintLabelKey, "蓝图复制粘贴时保留无带分拣器");
            Add("KEY" + SnapKeyName, "[SORTER]无带分拣器切换");
            Add(SnapTipKey, "无带分拣器吸附目标切换");
            Add(NoBeltTipKey, "切换吸附位置");
            Add(NoBeltReverseTipKey, "反转分拣器方向");
            I18N.Apply();
        }

        // 快捷键始终可配置，不依赖功能开关。
        private static void RegisterSnapKey()
        {
            try
            {
                SnapKey = CustomKeyBindSystem.RegisterKeyBindWithReturn<HoldKeyBind>(new BuiltinKey
                {
                    name = SnapKeyName,
                    key = new CombineKey((int)KeyCode.R, 0, ECombineKeyAction.LongPress, false),
                    canOverride = true,
                    conflictGroup = KeyBindConflict.KEYBOARD_KEYBIND | KeyBindConflict.MOUSE_KEYBIND,
                });
            }
            catch (Exception ex)
            {
                SnapKey = null;
                Log.LogError($"{MOD_NAME} 快捷键注册失败：{ex}");
            }
        }

        private void InstallPatches()
        {
            _harmony = new Harmony(MOD_GUID);
            try
            {
                _harmony.PatchAll(typeof(NoBeltPlacement));
                _harmony.PatchAll(typeof(NoBeltBlueprintCopyPatches));
                _harmony.PatchAll(typeof(NoBeltBlueprintPastePatches));
                _harmony.PatchAll(typeof(NoBeltPrebuildTaggingPatches));
                _harmony.PatchAll(typeof(NoBeltBuildMarkPatches));
                _harmony.PatchAll(typeof(KeyTipsPatches));
                Log.LogInfo($"{MOD_NAME} v{MOD_VERSION} 已加载，支持游戏 0.10.35.29659。");
            }
            catch (Exception ex)
            {
                Log.LogError($"{MOD_NAME} 补丁安装失败：{ex}");
            }
        }

        private void OnDestroy()
        {
            if (NoBeltManualEnabledConfig != null)
            {
                NoBeltManualEnabledConfig.SettingChanged -= OnNoBeltManualEnabledChanged;
            }

            if (NoBeltBlueprintEnabledConfig != null)
            {
                NoBeltBlueprintEnabledConfig.SettingChanged -= OnNoBeltBlueprintEnabledChanged;
            }

            MyConfigWindow.OnUICreated -= CreateUI;
            NoBeltState.ResetPlacement();
            NoBeltCopyState.Reset();
            NoBeltPasteState.Reset();
            NoBeltCreationState.Clear();
            _harmony?.UnpatchSelf();
            _harmony = null;
            SnapTip = null;
            SnapKey = null;
            Log = null;
        }

        // 保留游戏对象各自的 == null 语义，不用连续的 ?. 代替。
        private static bool TryGetBuildContext(out Player player, out PlayerAction_Build actionBuild)
        {
            actionBuild = null;
            player = GameMain.mainPlayer;
            if (player == null)
            {
                return false;
            }

            PlayerController controller = player.controller;
            if (controller == null)
            {
                return false;
            }

            actionBuild = controller.actionBuild;
            if (actionBuild == null)
            {
                return false;
            }

            return true;
        }

        // 仅取消手持分拣器，不关闭其他建造工具。
        private static void OnNoBeltManualEnabledChanged(object sender, EventArgs args)
        {
            try
            {
                NoBeltState.ResetPlacement();
                NoBeltCreationState.Clear();

                if (!TryGetBuildContext(out Player player, out PlayerAction_Build actionBuild))
                {
                    return;
                }

                int inhandItemId = player.inhandItemId;
                if (inhandItemId <= 0)
                {
                    return;
                }

                ItemProto item = LDB.items.Select(inhandItemId);
                if (item == null)
                {
                    return;
                }

                PrefabDesc prefabDesc = item.prefabDesc;
                if (prefabDesc == null || !prefabDesc.isInserter)
                {
                    return;
                }

                player.SetHandItems(0, 0);
                actionBuild.Close();
            }
            catch (Exception ex)
            {
                Log?.LogError($"手动建造时生成无带分拣器开关切换处理异常：{ex}");
            }
        }

        // 仅取消待粘贴的蓝图。清空手持物后重新读取当前工具。
        private static void OnNoBeltBlueprintEnabledChanged(object sender, EventArgs args)
        {
            try
            {
                NoBeltCopyState.Reset();
                NoBeltPasteState.Reset();
                NoBeltCreationState.Clear();

                if (!TryGetBuildContext(out Player player, out PlayerAction_Build actionBuild))
                {
                    return;
                }

                if (actionBuild.blueprintMode != EBlueprintMode.Paste
                    || actionBuild.blueprintPasteTool == null
                    || actionBuild.blueprintPasteTool.blueprint == null)
                {
                    return;
                }

                player.SetHandItems(0, 0);
                if (actionBuild.blueprintPasteTool.active)
                {
                    actionBuild.blueprintPasteTool._Close();
                }

                actionBuild.Close();
            }
            catch (Exception ex)
            {
                Log?.LogError($"蓝图复制粘贴时保留无带分拣器开关切换处理异常：{ex}");
            }
        }

        // 在 UXAssist 配置窗口中注册“无带分拣器”页签和两个复选框。
        private static void CreateUI(MyConfigWindow wnd, RectTransform trans)
        {
            wnd.AddSplitter(trans, 10f);
            wnd.AddTabGroup(trans, MenuLabelKey, "tab-group-no-belt-build-enhanced");
            RectTransform tab = wnd.AddTab(trans, MenuLabelKey);
            float y = 10f;
            wnd.AddCheckBox(10f, y, tab, NoBeltManualEnabledConfig, NoBeltManualLabelKey, 16);
            y += 36f;
            wnd.AddCheckBox(10f, y, tab, NoBeltBlueprintEnabledConfig, NoBeltBlueprintLabelKey, 16);
        }

        // 安全的按键读取：菜单选项打开前，CommonAPI 扩展的 override_keys 长度可能尚未调整。
        // 快捷键读取按住状态（HoldKeyBind）；设置界面仍按 BuiltinKey 的 LongPress 动作显示“长按 R”。
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool IsSnapKeyHeld()
        {
            PressKeyBind key = SnapKey;
            if (key == null || VFInput.inputing || VFInput.onGUI)
            {
                return false;
            }

            CombineKey[] keys = VFInput.override_keys;
            int id = key.defaultBind.id;
            if (keys == null || id < 0 || id >= keys.Length)
            {
                return false;
            }

            return key.keyValue;
        }
    }
}
