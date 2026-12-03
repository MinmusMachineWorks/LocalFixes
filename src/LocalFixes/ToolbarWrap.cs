using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSP.UI;
using KSP.UI.Screens;
using ToolbarControl_NS;
using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// Puts mods that add their buttons straight to the stock app launcher under ToolbarController,
    /// so its settings can show, hide or move them (to Blizzy's toolbar, say) like any other mod's.
    ///
    /// Buttons are listed in LOCALFIXES_TOOLBAR_WRAP (GameData/zz_LocalFixes/ToolbarWrap.cfg). Each
    /// MOD has the mod's <c>assembly</c> (DLL name), a display <c>name</c> and an <c>icon</c> path
    /// relative to GameData (no extension), as ToolbarController loads it from disk. A mod with more
    /// than one button picks one with <c>type</c> (the class that adds it) and, if that class adds
    /// more than one, <c>callback</c> (the name of its on-click method); each picked button is its
    /// own entry in ToolbarController.
    ///
    /// A button's owner is the assembly and class that define its click callbacks (compiler-made
    /// classes for lambdas count as the class they're in). A Harmony postfix on
    /// <c>ApplicationLauncher.AddModApplication</c> sees every button as it's added, so buttons a mod
    /// adds late or adds again (on a vessel switch, say) are caught too. On the next frame the
    /// button is hidden (VisibleInScenes = NEVER, through the launcher's own logic, so nothing is
    /// destroyed) and a ToolbarControl stand-in takes its place in the same scenes. The stand-in
    /// sets the hidden button's state and calls the mod's own callbacks, as the stock button would:
    /// click (on and off), hover, and right-click (read at click time, since mods set
    /// <c>onRightClick</c> after adding the button). If the mod changes its button's state itself
    /// (e.g. its window's close box), the stand-in follows; when the mod removes its button, the
    /// stand-in goes too. On a scene change every hidden button gets its scenes back and its
    /// stand-in goes; buttons a mod keeps for the whole game are wrapped again at the next
    /// launcher-ready.
    ///
    /// What a stand-in can't carry: a mod that places a menu or window at its button's position
    /// (<c>GetAnchor</c>, e.g. Kerbal Engineer's and SCANsat's hover menus) would draw it at the hidden
    /// button, and a mod that swaps its button's icon keeps the one in the config.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class ToolbarWrap : MonoBehaviour
    {
        private const string NodeName = "LOCALFIXES_TOOLBAR_WRAP";

        private sealed class Entry
        {
            internal string Assembly, Type, Callback, Name, Icon;

            // Assembly-only entries keep the namespace they've always had, so ToolbarController
            // settings saved for them still apply.
            internal string NameSpace =>
                "LocalFixes_" + Assembly + (Type == null ? "" : "_" + Type) + (Callback == null ? "" : "_" + Callback);

            internal bool Matches(string assembly, string type, string callback) =>
                string.Equals(Assembly, assembly, StringComparison.OrdinalIgnoreCase) &&
                (Type == null || Type == type) &&
                (Callback == null || Callback == callback);
        }

        private sealed class Wrapped
        {
            internal Entry Entry;
            internal ApplicationLauncherButton Original;
            internal ToolbarControl Proxy;
            internal ApplicationLauncher.AppScenes Scenes;
        }

        private static ToolbarWrap _instance;
        private static readonly List<ApplicationLauncherButton> Pending = new List<ApplicationLauncherButton>();

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Wrapped> _wrapped = new List<Wrapped>();
        private bool _registered;

        private void Awake()
        {
            _instance = this;
            DontDestroyOnLoad(this);
            GameEvents.onGUIApplicationLauncherReady.Add(OnLauncherReady);
            GameEvents.onGameSceneLoadRequested.Add(OnSceneChange);

            var harmony = new Harmony("LocalFixes.ToolbarWrap");
            var postfix = new HarmonyMethod(typeof(ToolbarWrap), nameof(AddedPostfix));
            foreach (MethodInfo m in typeof(ApplicationLauncher).GetMethods(BindingFlags.Instance | BindingFlags.Public))
                if (m.Name == "AddModApplication" && m.ReturnType == typeof(ApplicationLauncherButton))
                    harmony.Patch(m, postfix: postfix);
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(OnLauncherReady);
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneChange);
        }

        private static void AddedPostfix(ApplicationLauncherButton __result)
        {
            if (__result != null && _instance != null && _instance._entries.Count > 0) Pending.Add(__result);
        }

        private void Register()
        {
            _registered = true;
            var names = new List<string>();
            foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes(NodeName))
            foreach (ConfigNode mod in root.GetNodes("MOD"))
            {
                var e = new Entry
                {
                    Assembly = mod.GetValue("assembly"),
                    Type = NullIfEmpty(mod.GetValue("type")),
                    Callback = NullIfEmpty(mod.GetValue("callback")),
                    Name = mod.GetValue("name"),
                    Icon = mod.GetValue("icon"),
                };
                if (string.IsNullOrEmpty(e.Assembly) || string.IsNullOrEmpty(e.Icon)) continue;
                if (string.IsNullOrEmpty(e.Name)) e.Name = e.Assembly;
                _entries.Add(e);
                ToolbarControl.RegisterMod(e.NameSpace, e.Name);
                names.Add(e.Name);
            }
            Debug.Log($"[LocalFixes] ToolbarController wraps: {string.Join(", ", names.ToArray())}");
        }

        private static string NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s.Trim();

        private void OnLauncherReady()
        {
            if (!_registered) Register();
            if (_entries.Count == 0 || ApplicationLauncher.Instance == null) return;
            // Buttons added before the first launcher-ready (before the config was read).
            foreach (ApplicationLauncherButton button in FindObjectsOfType<ApplicationLauncherButton>())
                if (!Pending.Contains(button)) Pending.Add(button);
        }

        private void OnSceneChange(GameScenes scene)
        {
            // Give each mod its button back. A mod that keeps one button for the whole game (Final
            // Frontier, FAR) would otherwise keep a hidden button with no stand-in; the next
            // launcher-ready finds it again and wraps it in the new scene.
            Pending.Clear();
            foreach (Wrapped w in _wrapped)
            {
                if (w.Original != null) w.Original.VisibleInScenes = w.Scenes;
                if (w.Proxy != null) Destroy(w.Proxy.gameObject);
            }
            _wrapped.Clear();
        }

        private void WrapPending()
        {
            if (ApplicationLauncher.Instance == null) return;
            for (int i = 0; i < Pending.Count; i++)
            {
                ApplicationLauncherButton button = Pending[i];
                if (button == null || button.VisibleInScenes == ApplicationLauncher.AppScenes.NEVER) continue;
                if (_wrapped.Exists(w => w.Original == button)) continue;
                if (!Owner(button, out string assembly, out string type, out string callback)) continue;
                Entry e = _entries.Find(x => x.Matches(assembly, type, callback));
                if (e != null) Wrap(e, button);
            }
            Pending.Clear();
        }

        private void Wrap(Entry e, ApplicationLauncherButton original)
        {
            // One stand-in per entry. A mod that removed its button and added it again gets a new
            // one; a second live button matching the same entry is left on the stock launcher.
            Wrapped old = _wrapped.Find(w => w.Entry == e);
            if (old != null)
            {
                if (old.Original != null)
                {
                    Debug.LogWarning($"[LocalFixes] ToolbarWrap: a second {e.Name} button matches; give its MOD a type or callback to tell them apart");
                    return;
                }
                if (old.Proxy != null) Destroy(old.Proxy.gameObject);
                _wrapped.Remove(old);
            }

            ApplicationLauncher.AppScenes scenes = original.VisibleInScenes;
            original.VisibleInScenes = ApplicationLauncher.AppScenes.NEVER;

            var go = new GameObject("LocalFixes.ToolbarWrap." + e.NameSpace);
            var proxy = go.AddComponent<ToolbarControl>();
            proxy.AddToAllToolbars(
                () => { if (original != null) { original.SetTrue(false); original.onTrue?.Invoke(); } },
                () => { if (original != null) { original.SetFalse(false); original.onFalse?.Invoke(); } },
                () => { if (original != null) original.onHover?.Invoke(); },
                () => { if (original != null) original.onHoverOut?.Invoke(); },
                null, null,
                scenes, e.NameSpace, e.NameSpace + "_button", e.Icon, e.Icon, e.Name);
            proxy.AddLeftRightClickCallbacks(null, () => { if (original != null) original.onRightClick?.Invoke(); });
            if (IsOn(original)) proxy.SetTrue(false);

            _wrapped.Add(new Wrapped { Entry = e, Original = original, Proxy = proxy, Scenes = scenes });
            Debug.Log($"[LocalFixes] put {e.Name}'s button under ToolbarController");
        }

        private void Update()
        {
            if (Pending.Count > 0) WrapPending();

            // Follow state changes the mod makes to its own (hidden) button; drop stand-ins whose
            // button the mod removed.
            for (int i = _wrapped.Count - 1; i >= 0; i--)
            {
                Wrapped w = _wrapped[i];
                if (w.Original == null || w.Proxy == null)
                {
                    if (w.Proxy != null) Destroy(w.Proxy.gameObject);
                    _wrapped.RemoveAt(i);
                    continue;
                }
                bool on = IsOn(w.Original);
                if (on != w.Proxy.buttonActive)
                {
                    if (on) w.Proxy.SetTrue(false);
                    else w.Proxy.SetFalse(false);
                }
            }
        }

        private static bool IsOn(ApplicationLauncherButton b) =>
            b.toggleButton != null && b.toggleButton.CurrentState == UIRadioButton.State.True;

        /// <summary>
        /// The assembly and class that define the button's callbacks (other than KSP's own), and the
        /// on-click method's name.
        /// </summary>
        private static bool Owner(ApplicationLauncherButton b, out string assembly, out string type, out string callback)
        {
            assembly = type = callback = null;
            Delegate[] callbacks = { b.onTrue, b.onFalse, b.onLeftClick, b.onEnable, b.onHover };
            foreach (Delegate d in callbacks)
            {
                if (d == null) continue;
                foreach (Delegate single in d.GetInvocationList())
                {
                    Type t = single.Method.DeclaringType;
                    string name = t?.Assembly.GetName().Name;
                    if (string.IsNullOrEmpty(name) || name == "Assembly-CSharp") continue;
                    while (t.DeclaringType != null && t.Name.StartsWith("<")) t = t.DeclaringType;
                    assembly = name;
                    type = t.Name;
                    callback = single.Method.Name;
                    return true;
                }
            }
            return false;
        }
    }
}
