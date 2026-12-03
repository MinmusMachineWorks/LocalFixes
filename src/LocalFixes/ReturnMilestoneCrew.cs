using System;
using System.Reflection;
using HarmonyLib;
using KSPAchievements;
using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// Stock's "Return from orbit / flyby / surface" milestones record a crewed return only when
    /// the crewed vessel made that trip.
    ///
    /// <c>CelestialBodyReturn.OnVesselSituationChange</c> runs for every vessel that lands or
    /// splashes down on the home world. It calls <c>CrewSensitiveComplete</c>, which sets the node's
    /// crewed (or uncrewed) flag, before it checks the vessel's trip log for the flyby, orbit or
    /// landing the node is about. So a crewed suborbital hop marks Kerbin's Return From Orbit as
    /// crewed, and the first probe back from orbit then completes it as crewed ("completed" in the
    /// save rather than "completedUnmanned"). Mods that read <c>IsCompleteManned</c> take that as a
    /// crew returned from orbit: ReStrategia's Kerbin and Mun programs lock, Tourism Overhaul's
    /// tourist contracts open.
    ///
    /// A Harmony prefix keeps the node's two flags, and a postfix puts them back unless the vessel's
    /// trip log has the entry the node's level needs (FlyBy: Flyby, Orbit: Orbit, Surface: Land, on
    /// the node's body). SubOrbit and Flight levels never complete, so their flags are always put
    /// back. A qualifying vessel's flags stand as stock set them.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class ReturnMilestoneCrew : MonoBehaviour
    {
        private static AccessTools.FieldRef<CelestialBodyReturn, CelestialBody> _body;
        private static MethodInfo _setManned, _setUnmanned;

        private void Awake()
        {
            try
            {
                Apply();
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalFixes] ReturnMilestoneCrew: {e}");
            }
            Destroy(this);
        }

        private static void Apply()
        {
            MethodInfo target = AccessTools.Method(typeof(CelestialBodyReturn), "OnVesselSituationChange");
            _setManned = AccessTools.PropertySetter(typeof(ProgressNode), nameof(ProgressNode.IsCompleteManned));
            _setUnmanned = AccessTools.PropertySetter(typeof(ProgressNode), nameof(ProgressNode.IsCompleteUnmanned));
            _body = AccessTools.FieldRefAccess<CelestialBodyReturn, CelestialBody>("body");
            if (target == null || _setManned == null || _setUnmanned == null)
            {
                Debug.LogWarning("[LocalFixes] ReturnMilestoneCrew: CelestialBodyReturn's handler or ProgressNode's setters not found; not patched");
                return;
            }
            new Harmony("LocalFixes.ReturnMilestoneCrew").Patch(target,
                prefix: new HarmonyMethod(typeof(ReturnMilestoneCrew), nameof(Prefix)),
                postfix: new HarmonyMethod(typeof(ReturnMilestoneCrew), nameof(Postfix)));
            Debug.Log("[LocalFixes] ReturnMilestoneCrew: patched CelestialBodyReturn.OnVesselSituationChange");
        }

        private static void Prefix(CelestialBodyReturn __instance, out int __state) =>
            __state = (__instance.IsCompleteManned ? 1 : 0) | (__instance.IsCompleteUnmanned ? 2 : 0);

        private static void Postfix(CelestialBodyReturn __instance, GameEvents.HostedFromToAction<Vessel, Vessel.Situations> vs, int __state)
        {
            bool manned = (__state & 1) != 0, unmanned = (__state & 2) != 0;
            if (__instance.IsCompleteManned == manned && __instance.IsCompleteUnmanned == unmanned) return;
            if (vs.host != null && Qualifies(__instance, vs.host)) return;

            _setManned.Invoke(__instance, new object[] { manned });
            _setUnmanned.Invoke(__instance, new object[] { unmanned });
            Debug.Log($"[LocalFixes] ReturnMilestoneCrew: {vs.host?.vesselName} didn't make the trip for {__instance.Id} ({__instance.Level}); its crew flags are left as they were");
        }

        private static bool Qualifies(CelestialBodyReturn node, Vessel v)
        {
            CelestialBody body = _body(node);
            if (body == null) return false;
            FlightLog.EntryType entry;
            switch (node.Level)
            {
                case ReturnFrom.FlyBy: entry = FlightLog.EntryType.Flyby; break;
                case ReturnFrom.Orbit: entry = FlightLog.EntryType.Orbit; break;
                case ReturnFrom.Surface: entry = FlightLog.EntryType.Land; break;
                default: return false;
            }
            return VesselTripLog.FromVessel(v).Log.HasEntry(entry, body.name);
        }
    }
}
