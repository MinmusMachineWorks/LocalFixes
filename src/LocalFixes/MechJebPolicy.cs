using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// MechJeb as a probe's computer only, with just its autopilot windows. Settings are in
    /// LOCALFIXES_MECHJEB (GameData/zz_LocalFixes/MechJeb.cfg). Does nothing without MechJeb.
    ///
    /// <b>Crew lockout</b> (<c>crewLockout = true</c>): MechJeb is off on a vessel that a kerbal
    /// aboard can fly, that is a non-tourist kerbal in a part with a <c>ModuleCommand</c> (a crewed
    /// pod or cockpit). A probe core on a crewed ship doesn't get around it; tourists, and crew in
    /// parts that can't command (cabins, labs), don't count. It works by making
    /// <c>VesselExtensions.GetMasterMechJeb</c> return null (a prefix that skips it) for that vessel, which is what MechJeb
    /// does when every MechJeb part is switched off with its own part-menu toggle: no windows, no
    /// toolbar menu, and an engaged autopilot stops steering until the crew leaves. The toolbar
    /// button's click is guarded, since MechJeb doesn't check for a missing master there.
    ///
    /// <b>Hidden windows</b> (<c>hideWindow = TypeName</c>, one per line): those MechJeb windows
    /// are closed and left out of MechJeb's menu, in flight and in the editor: on MechJeb 2.15 with
    /// <c>DisplayModule.Hidden</c>, the flag its career unlocks use; on 2.16 (the new UI), which
    /// has no such flag, with a postfix on <c>DisplayModule.ShowInMenu</c>, which its menu and
    /// window shortcuts check. The modules themselves still load, so
    /// other modules that use them keep working. Applied after MechJeb loads a vessel's settings
    /// and after its career unlock check, which can unhide a window. Custom info windows are all
    /// <c>MechJebModuleCustomInfoWindow</c>, so one line hides them all.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class MechJebPolicy : MonoBehaviour
    {
        private const string NodeName = "LOCALFIXES_MECHJEB";
        private const string HarmonyId = "com.minmusmachineworks.localfixes.mechjeb";

        private static readonly HashSet<string> Hidden = new HashSet<string>(StringComparer.Ordinal);
        private static bool _crewLockout;

        private static Type _displayModule;
        private static FieldInfo _hiddenField;
        private static PropertyInfo _enabledProperty;
        private static MethodInfo _getComputerModules;

        // Crew check per vessel, refreshed each physics step (GetMasterMechJeb is called often).
        private static readonly Dictionary<Guid, bool> CrewCache = new Dictionary<Guid, bool>();
        private static float _cacheTime = -1f;

        private void Start()
        {
            Type core = AccessTools.TypeByName("MuMech.MechJebCore");
            if (core == null) return;

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes(NodeName))
            {
                if (node.HasValue("crewLockout")) bool.TryParse(node.GetValue("crewLockout"), out _crewLockout);
                foreach (string name in node.GetValues("hideWindow")) Hidden.Add(name.Trim());
            }

            _displayModule = AccessTools.TypeByName("MuMech.DisplayModule");
            _hiddenField = AccessTools.Field(_displayModule, "Hidden");
            _enabledProperty = AccessTools.Property(AccessTools.TypeByName("MuMech.ComputerModule"), "Enabled");
            _getComputerModules = AccessTools.Method(core, "GetComputerModules")?.MakeGenericMethod(_displayModule);

            var harmony = new Harmony(HarmonyId);
            int patched = 0;
            if (_crewLockout)
            {
                patched += Patch(harmony, AccessTools.Method("MuMech.VesselExtensions:GetMasterMechJeb"), prefix: nameof(MasterPrefix));
                patched += Patch(harmony, AccessTools.Method("MuMech.MechJebModuleMenu:ShowHideMasterWindow"), prefix: nameof(ShowHidePrefix));
            }
            if (Hidden.Count > 0)
            {
                patched += Patch(harmony, AccessTools.Method(core, "OnLoad", new[] { typeof(ConfigNode) }), postfix: nameof(CoreLoadedPostfix));
                patched += Patch(harmony, AccessTools.Method(_displayModule, "UnlockCheck"), postfix: nameof(UnlockCheckPostfix));
                if (_hiddenField == null)
                    patched += Patch(harmony, AccessTools.PropertyGetter(_displayModule, "ShowInMenu"), postfix: nameof(ShowInMenuPostfix));
            }
            Debug.Log($"[LocalFixes] MechJeb: crew lockout {(_crewLockout ? "on" : "off")}, {Hidden.Count} windows hidden, {patched} patches");
        }

        private static int Patch(Harmony harmony, MethodInfo target, string prefix = null, string postfix = null)
        {
            if (target == null)
            {
                Debug.LogWarning($"[LocalFixes] MechJeb: patch target for {prefix ?? postfix} not found; skipped");
                return 0;
            }
            // Harmony patches only the declaring type's method: UnlockCheck, say, is DisplayModule's
            // own on MechJeb 2.15 and only ComputerModule's on 2.16 (Hide filters by type either way).
            if (target.DeclaringType != target.ReflectedType)
                target = AccessTools.DeclaredMethod(target.DeclaringType, target.Name, Array.ConvertAll(target.GetParameters(), p => p.ParameterType));
            try
            {
                harmony.Patch(target,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(MechJebPolicy), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(MechJebPolicy), postfix));
                return 1;
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalFixes] MechJeb: patching {target.DeclaringType?.Name}.{target.Name} failed: {e}");
                return 0;
            }
        }

        // ---- crew lockout --------------------------------------------------------------------

        // Skipping the original returns null (no master MechJeb) without naming MechJeb's types.
        private static bool MasterPrefix(Vessel vessel) => vessel == null || !CrewCanFly(vessel);

        private static bool ShowHidePrefix() =>
            FlightGlobals.ActiveVessel == null || !CrewCanFly(FlightGlobals.ActiveVessel);

        /// <summary>A non-tourist kerbal is in a part that can command the vessel.</summary>
        internal static bool CrewCanFly(Vessel vessel)
        {
            if (_cacheTime != Time.fixedTime)
            {
                CrewCache.Clear();
                _cacheTime = Time.fixedTime;
            }
            if (CrewCache.TryGetValue(vessel.id, out bool cached)) return cached;

            bool result = false;
            if (vessel.loaded)
            {
                foreach (Part part in vessel.parts)
                {
                    if (part.protoModuleCrew.Count == 0 || part.FindModuleImplementing<ModuleCommand>() == null) continue;
                    foreach (ProtoCrewMember kerbal in part.protoModuleCrew)
                    {
                        if (kerbal.type == ProtoCrewMember.KerbalType.Tourist) continue;
                        result = true;
                        break;
                    }
                    if (result) break;
                }
            }
            CrewCache[vessel.id] = result;
            return result;
        }

        // ---- hidden windows ------------------------------------------------------------------

        private static void CoreLoadedPostfix(object __instance)
        {
            if (_getComputerModules?.Invoke(__instance, null) is IEnumerable modules)
                foreach (object module in modules) Hide(module);
        }

        private static void UnlockCheckPostfix(object __instance) => Hide(__instance);

        private static void ShowInMenuPostfix(object __instance, ref bool __result)
        {
            if (__result && Hidden.Contains(__instance.GetType().Name)) __result = false;
        }

        private static void Hide(object module)
        {
            if (module == null || !Hidden.Contains(module.GetType().Name)) return;
            _hiddenField?.SetValue(module, true);
            if (_enabledProperty != null && (bool)_enabledProperty.GetValue(module)) _enabledProperty.SetValue(module, false);
        }
    }
}
