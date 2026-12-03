using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// Stops Ship Manifest's windows (Transfer, Manifest, Roster, Control, Settings, Debugger)
    /// changing size while the camera is dragged.
    ///
    /// Each window starts resizing on a <c>MouseDown</c> over its corner handle, of any mouse
    /// button, and stops only when <c>SMAddon.OnGUI</c> sees a <c>MouseUp</c> event. While resizing,
    /// every frame's <c>Mouse.delta</c> changes the window's size. A camera drag (right button,
    /// cursor locked) moves <c>Mouse.delta</c> a lot, so a resize left on, or started by the right
    /// button over the handle, reshapes the window as the camera turns.
    ///
    /// A Harmony prefix on <c>SMAddon.OnGUI</c> ends any resize (<c>GuiUtils.ResetResize</c>, Ship
    /// Manifest's own) whenever the left button isn't held, so a window resizes only while it's
    /// dragged by its handle with the left button. Does nothing without Ship Manifest.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class ShipManifestResize : MonoBehaviour
    {
        private static Action _resetResize;

        private void Awake()
        {
            try
            {
                Apply();
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalFixes] ShipManifestResize: {e}");
            }
            Destroy(this);
        }

        private static void Apply()
        {
            MethodInfo onGui = AccessTools.Method("ShipManifest.SMAddon:OnGUI");
            MethodInfo reset = AccessTools.Method("ShipManifest.Windows.GuiUtils:ResetResize");
            if (onGui == null || reset == null)
            {
                if (AccessTools.TypeByName("ShipManifest.SMAddon") != null)
                    Debug.LogWarning("[LocalFixes] ShipManifestResize: Ship Manifest's OnGUI or ResetResize not found; not patched");
                return;
            }
            _resetResize = (Action)Delegate.CreateDelegate(typeof(Action), reset);
            new Harmony("LocalFixes.ShipManifestResize").Patch(onGui,
                prefix: new HarmonyMethod(typeof(ShipManifestResize), nameof(OnGuiPrefix)));
            Debug.Log("[LocalFixes] ShipManifestResize: patched SMAddon.OnGUI");
        }

        private static void OnGuiPrefix()
        {
            if (!Input.GetMouseButton(0)) _resetResize();
        }
    }
}
