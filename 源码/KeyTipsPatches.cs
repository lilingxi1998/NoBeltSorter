using CommonAPI.Systems;
using HarmonyLib;
using UnityEngine.UI;
using UXAssist.Common;

namespace NoBeltSorter
{
    // 屏幕右下角的按键提示列表。
    [HarmonyPatch]
    internal static class KeyTipsPatches
    {
        private static string _lastTipKey;
        private static string _lastTipText;

        // 基础提示注册时追加本 mod 的提示；语言或按键变更时游戏会重建提示列表，因此这里总是按当前按键取文字。
        [HarmonyPostfix]
        [HarmonyPatch(typeof(UIKeyTips), "RegisterAllTips")]
        private static void RegisterAllTips_Postfix(UIKeyTips __instance)
        {
            _lastTipKey = null;
            _lastTipText = null;

            PressKeyBind key = NoBeltSorterPlugin.SnapKey;
            if (key == null)
            {
                return;
            }

            string keyText = KeyBindings.GetKeyBindingText(key);
            NoBeltSorterPlugin.SnapTip = __instance.RegisterTip(keyText, NoBeltSorterPlugin.SnapTipKey.Translate());
        }

        // 只有已锁存“无带手动建造”且当前目标对有效（R 有效）时才显示提示。
        [HarmonyPostfix]
        [HarmonyPatch(typeof(UIKeyTips), "UpdateTipDesiredState")]
        private static void UpdateTipDesiredState_Postfix()
        {
            UIKeyTipNode tip = NoBeltSorterPlugin.SnapTip;
            if (tip == null)
            {
                return;
            }

            bool desired = NoBeltState.RKeyEffective && !VFInput.onGUI && !VFInput.inCombatScreenGUI;
            UIGame uiGame = UIRoot.instance?.uiGame;
            if (uiGame == null || uiGame.dashboard.active || UIGame.viewMode >= EViewMode.Globe)
            {
                desired = false;
            }

            Text textComp = tip.tipTextComp;
            if (textComp != null)
            {
                string tipKey;
                if (NoBeltState.IsBeltBeltPair)
                {
                    tipKey = NoBeltSorterPlugin.NoBeltTipKey;
                }
                else if (NoBeltState.IsBuildingBeltPair)
                {
                    tipKey = NoBeltSorterPlugin.NoBeltReverseTipKey;
                }
                else
                {
                    tipKey = NoBeltSorterPlugin.SnapTipKey;
                }

                string tipText;
                if (tipKey == _lastTipKey && _lastTipText != null)
                {
                    tipText = _lastTipText;
                }
                else
                {
                    tipText = tipKey.Translate();
                    _lastTipKey = tipKey;
                    _lastTipText = tipText;
                }

                if (textComp.text != tipText)
                {
                    textComp.text = tipText;
                }
            }

            tip.desired = desired;
        }
    }
}
