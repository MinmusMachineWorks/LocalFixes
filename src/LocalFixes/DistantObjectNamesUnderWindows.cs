using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LocalFixes
{
    /// <summary>
    /// Stops Distant Object Enhancement showing a body's or vessel's name while the mouse is over
    /// a window.
    ///
    /// In flight, DOE shows the name of the flare under the mouse (within 1°) with a plain IMGUI
    /// <c>GUI.Label</c> drawn next to the flare. It checks only the angle to the mouse, not what the
    /// mouse is over, and IMGUI draws after KSP's uGUI canvases, so pointing at any window over a
    /// flare (KER, MechJeb, LightLag, stock) puts the name on top of that window.
    ///
    /// A prefix on <c>DistantObject.FlareDraw.UpdateNameShown</c> skips the mouseover check when
    /// the mouse is over a uGUI object (<see cref="EventSystem.IsPointerOverGameObject()"/>) or an
    /// IMGUI window. DOE clears the shown name each frame before that check, so skipping it shows
    /// nothing. Its Alt + right-drag "show every name" mode is left alone.
    ///
    /// IMGUI windows are tracked by a postfix on <c>GUI.DoWindow</c> and <c>GUI.DoModalWindow</c>,
    /// which every <c>GUI.Window</c>, <c>GUI.ModalWindow</c> and <c>GUILayout.Window</c> overload
    /// goes through: each records its window's screen rect (through <c>GUI.matrix</c>, which some
    /// mods scale). Windows drawn this frame or last frame count, since DOE's check runs in
    /// <c>Update</c>, before this frame's <c>OnGUI</c>.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class DistantObjectNamesUnderWindows : MonoBehaviour
    {
        private static List<Rect> _thisFrame = new List<Rect>();
        private static List<Rect> _lastFrame = new List<Rect>();
        private static int _frame = -1;

        private void Awake()
        {
            try
            {
                Apply();
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalFixes] DistantObjectNamesUnderWindows: {e}");
            }
            Destroy(this);
        }

        private static void Apply()
        {
            Type flareDraw = AccessTools.TypeByName("DistantObject.FlareDraw");
            if (flareDraw == null) return;

            var harmony = new Harmony("LocalFixes.DistantObjectNamesUnderWindows");
            var record = new HarmonyMethod(typeof(DistantObjectNamesUnderWindows), nameof(RecordWindow));
            harmony.Patch(AccessTools.Method(typeof(GUI), "DoWindow"), postfix: record);
            harmony.Patch(AccessTools.Method(typeof(GUI), "DoModalWindow"), postfix: record);
            harmony.Patch(AccessTools.Method(flareDraw, "UpdateNameShown"),
                prefix: new HarmonyMethod(typeof(DistantObjectNamesUnderWindows), nameof(SkipOverUI)));
            Debug.Log("[LocalFixes] DistantObjectNamesUnderWindows: patched DistantObject.FlareDraw.UpdateNameShown");
        }

        private static void NextFrame()
        {
            int frame = Time.frameCount;
            if (frame == _frame) return;
            List<Rect> spare = _lastFrame;
            _lastFrame = _thisFrame;
            _thisFrame = spare;
            _thisFrame.Clear();
            if (frame != _frame + 1) _lastFrame.Clear(); // a frame drew no windows
            _frame = frame;
        }

        private static void RecordWindow(Rect __result)
        {
            NextFrame();
            Matrix4x4 m = GUI.matrix;
            Vector3 a = m.MultiplyPoint3x4(new Vector3(__result.xMin, __result.yMin, 0f));
            Vector3 b = m.MultiplyPoint3x4(new Vector3(__result.xMax, __result.yMax, 0f));
            _thisFrame.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
        }

        private static bool MouseOverIMGUIWindow()
        {
            NextFrame();
            Vector2 mouse = Input.mousePosition;
            mouse.y = Screen.height - mouse.y;
            foreach (Rect r in _thisFrame) if (r.Contains(mouse)) return true;
            foreach (Rect r in _lastFrame) if (r.Contains(mouse)) return true;
            return false;
        }

        private static bool SkipOverUI()
        {
            EventSystem events = EventSystem.current;
            bool overUI = (events != null && events.IsPointerOverGameObject()) || MouseOverIMGUIWindow();
            return !overUI;
        }
    }
}
