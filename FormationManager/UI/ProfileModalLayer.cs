using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;
using TaleWorlds.InputSystem;

namespace FormationManager.UI
{
    /// <summary>A separate focus layer prevents widget-level input reaching the screen behind it.</summary>
    internal sealed class ProfileModalLayer : IDisposable
    {
        private readonly ScreenBase _screen;
        private readonly ScreenLayer? _previous;
        private readonly GauntletLayer _layer;
        private readonly ProfileDialogVM _dialog;
        private GauntletMovieIdentifier? _movie;
        private bool _disposed;
        public ProfileModalLayer(ProfileDialogVM dialog)
        {
            _dialog = dialog;
            _screen = ScreenManager.TopScreen;
            _previous = ScreenManager.FocusedLayer;
            _layer = new GauntletLayer("FormationProfileModal", 350, false);
            try
            {
                _movie = _layer.LoadMovie("FormationProfile.Dialog", dialog);
                _layer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
                _layer.IsFocusLayer = true;
                _screen.AddLayer(_layer);
                ScreenManager.TrySetFocus(_layer);
            }
            catch { Dispose(); throw; }
        }
        public void CheckEscape(ScreenLayer layer)
        {
            if (layer == _layer && layer.Input.IsKeyReleased(InputKey.Escape))
            {
                ProfilePartyShortcutPatch.SuppressNextFrame = true;
                _dialog.ExecuteCancel();
            }
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _layer.InputRestrictions.ResetInputRestrictions();
            _layer.IsFocusLayer = false;
            ScreenManager.TryLoseFocus(_layer);
            _screen.RemoveLayer(_layer);
            if (_movie != null) { _layer.ReleaseMovie(_movie); _movie = null; }
            if (_previous != null && ScreenManager.TopScreen == _screen) ScreenManager.TrySetFocus(_previous);
        }
    }

    [HarmonyPatch(typeof(GauntletLayer), "Tick")]
    internal static class ProfileModalEscapePatch
    {
        private static void Postfix(ScreenLayer __instance) => ProfileDialogVM.Active?.CheckEscape(__instance);
    }

    // Native screen shortcut polling ignores widget focus. Filter only its input
    // results; do not pause the native frame update or the modal's text handling.
    [HarmonyPatch]
    internal static class ProfilePartyShortcutPatch
    {
        [ThreadStatic] private static bool _blockThisFrame;
        public static bool SuppressNextFrame;
        private static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("SandBox.GauntletUI.GauntletPartyScreen"), "OnFrameTick");
        private static void Prefix(object __instance)
        {
            PartyCharacterVMMixin.TickSliderEdit();
            _blockThisFrame = ProfileDialogVM.Active?.IsOpen == true || SuppressNextFrame;
            SuppressNextFrame = false;
            if (!_blockThisFrame) return;
            var layer = AccessTools.Field(__instance.GetType(), "_gauntletLayer").GetValue(__instance) as ScreenLayer;
            if (layer?.Input.IsHotKeyReleased("Exit") == true) ProfileDialogVM.Active?.ExecuteCancel();
        }
        private static Exception? Finalizer(Exception? __exception) { _blockThisFrame = false; return __exception; }
        private static bool FilterInput(bool value) => !_blockThisFrame && value;
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.operand is MethodInfo method && method.DeclaringType?.FullName == "TaleWorlds.InputSystem.InputContext" && method.ReturnType == typeof(bool))
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ProfilePartyShortcutPatch), nameof(FilterInput)));
            }
        }
    }
}
