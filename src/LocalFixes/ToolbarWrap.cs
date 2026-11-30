using System;
using System.Collections;
using System.Collections.Generic;
using KSP.UI;
using KSP.UI.Screens;
using ToolbarControl_NS;
using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// Puts mods that add their buttons straight to the stock app launcher (Parallax, Firefly,
    /// EVE, Distant Object) under ToolbarController, so its settings can show, hide or move them
    /// like any other mod's.
    ///
    /// Mods are listed in LOCALFIXES_TOOLBAR_WRAP (GameData/zz_LocalFixes/ToolbarWrap.cfg): each MOD
    /// has the mod's <c>assembly</c> (DLL name), a display <c>name</c> and an <c>icon</c> path
    /// relative to GameData (no extension), as ToolbarController loads it from disk.
    ///
    /// Each mod is registered with ToolbarController at the main menu. In every scene, once the mod
    /// has added its own button, that button is hidden (VisibleInScenes = NEVER, through the
    /// launcher's own logic, so nothing is destroyed) and a ToolbarControl stand-in takes its place
    /// in the same scenes. Clicking the stand-in sets the hidden button's state and calls the mod's
    /// own callbacks, as the stock button would. If the mod changes its button's state itself (e.g.
    /// its window's close box), the stand-in follows.
    ///
    /// A button's owner is the assembly that defines its click callbacks. Mods add buttons at
    /// different times, so after each launcher-ready event the buttons are checked twice a second
    /// for ten seconds.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class ToolbarWrap : MonoBehaviour
    {
        private const string NodeName = "LOCALFIXES_TOOLBAR_WRAP";

        private sealed class Entry
        {
            internal string Assembly, Name, Icon;
            internal string NameSpace => "LocalFixes_" + Assembly;
        }

        private sealed class Wrapped
        {
            internal Entry Entry;
            internal ApplicationLauncherButton Original;
            internal ToolbarControl Proxy;
        }

        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Wrapped> _wrapped = new List<Wrapped>();
        private bool _registered;

        private void Awake()
        {
            DontDestroyOnLoad(this);
            GameEvents.onGUIApplicationLauncherReady.Add(OnLauncherReady);
            GameEvents.onGameSceneLoadRequested.Add(OnSceneChange);
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(OnLauncherReady);
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneChange);
        }

        private void Register()
        {
            _registered = true;
            foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes(NodeName))
            foreach (ConfigNode mod in root.GetNodes("MOD"))
            {
                var e = new Entry
                {
                    Assembly = mod.GetValue("assembly"),
                    Name = mod.GetValue("name"),
                    Icon = mod.GetValue("icon"),
                };
                if (string.IsNullOrEmpty(e.Assembly) || string.IsNullOrEmpty(e.Icon)) continue;
                if (string.IsNullOrEmpty(e.Name)) e.Name = e.Assembly;
                _entries[e.Assembly] = e;
                ToolbarControl.RegisterMod(e.NameSpace, e.Name);
            }
            Debug.Log($"[LocalFixes] ToolbarController wraps: {string.Join(", ", _entries.Keys)}");
        }

        private void OnLauncherReady()
        {
            if (!_registered) Register();
            if (_entries.Count == 0) return;
            StopAllCoroutines();
            StartCoroutine(Sweep());
        }

        private void OnSceneChange(GameScenes scene)
        {
            StopAllCoroutines();
            foreach (Wrapped w in _wrapped)
                if (w.Proxy != null) Destroy(w.Proxy.gameObject);
            _wrapped.Clear();
        }

        private IEnumerator Sweep()
        {
            for (int i = 0; i < 20; i++)
            {
                WrapNew();
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        private void WrapNew()
        {
            if (ApplicationLauncher.Instance == null) return;
            foreach (ApplicationLauncherButton button in FindObjectsOfType<ApplicationLauncherButton>())
            {
                if (button.VisibleInScenes == ApplicationLauncher.AppScenes.NEVER) continue;
                string owner = Owner(button);
                if (owner == null || !_entries.TryGetValue(owner, out Entry e)) continue;
                if (_wrapped.Exists(w => w.Entry == e && w.Original == button)) continue;
                Wrap(e, button);
            }
        }

        private void Wrap(Entry e, ApplicationLauncherButton original)
        {
            ApplicationLauncher.AppScenes scenes = original.VisibleInScenes;
            original.VisibleInScenes = ApplicationLauncher.AppScenes.NEVER;

            var go = new GameObject("LocalFixes.ToolbarWrap." + e.Assembly);
            var proxy = go.AddComponent<ToolbarControl>();
            proxy.AddToAllToolbars(
                () => { if (original != null) { original.SetTrue(false); original.onTrue?.Invoke(); } },
                () => { if (original != null) { original.SetFalse(false); original.onFalse?.Invoke(); } },
                scenes, e.NameSpace, e.NameSpace + "_button", e.Icon, e.Icon, e.Name);
            if (IsOn(original)) proxy.SetTrue(false);

            _wrapped.Add(new Wrapped { Entry = e, Original = original, Proxy = proxy });
            Debug.Log($"[LocalFixes] put {e.Name}'s button under ToolbarController");
        }

        private void Update()
        {
            // Follow state changes the mod makes to its own (hidden) button.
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

        /// <summary>The assembly that defines the button's callbacks, other than KSP's own.</summary>
        private static string Owner(ApplicationLauncherButton b)
        {
            Delegate[] callbacks = { b.onTrue, b.onFalse, b.onLeftClick, b.onEnable, b.onHover };
            foreach (Delegate d in callbacks)
            {
                if (d == null) continue;
                foreach (Delegate single in d.GetInvocationList())
                {
                    string name = single.Method.DeclaringType?.Assembly.GetName().Name;
                    if (!string.IsNullOrEmpty(name) && name != "Assembly-CSharp") return name;
                }
            }
            return null;
        }
    }
}
