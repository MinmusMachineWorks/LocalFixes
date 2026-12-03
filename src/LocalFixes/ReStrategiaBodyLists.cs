using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// Stops ReStrategia's body requirements freezing the Space Center for half a second at a time.
    ///
    /// ReStrategia's <c>CelestialBodyRequirement</c> (reached, orbited, landed, returned from, vessel en
    /// route...) and <c>ResearchBodiesRequirement</c> keep the bodies they're about as an unevaluated
    /// LINQ query (<c>GetDistinctBodiesForStrategy(id).SelectMany(GetBodiesUnderNode)</c>, filtered).
    /// <c>RequirementMet</c> calls <c>bodies.Contains</c> once for each of the game's progress-tracking
    /// bodies, and every call re-runs the query, which walks the whole system. With a big planet pack
    /// (OPM and MPE: 42 bodies) one check took about 530 ms. ReStrategia's <c>StrategyNotifier</c>
    /// re-checks every strategy at the Space Center, one strategy, then 0.05 s, then the next; its
    /// time-slicing can't split a single check. So once the Administration building reaches level 2 and
    /// the planetary programs and probes get past <c>MinimumFacilityLevelRequirement</c>, the Space Center
    /// froze for about 0.5 s out of every 0.6 s, and opening Administration (every strategy checked at
    /// once) took 18 s.
    ///
    /// A Harmony postfix on each class's <c>OnLoadFromConfig</c> evaluates the query once into a list.
    /// The bodies don't change during a game, so the results are the same.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class ReStrategiaBodyLists : MonoBehaviour
    {
        private static readonly Dictionary<Type, FieldInfo> BodyFields = new Dictionary<Type, FieldInfo>();

        private void Awake()
        {
            try
            {
                Apply();
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalFixes] ReStrategiaBodyLists: {e}");
            }
            Destroy(this);
        }

        private static void Apply()
        {
            if (AccessTools.TypeByName("ReStrategia.StrategiaStrategy") == null) return;
            var harmony = new Harmony("LocalFixes.ReStrategiaBodyLists");
            var patched = new List<string>();
            foreach (string name in new[] { "ReStrategia.CelestialBodyRequirement", "ReStrategia.ResearchBodiesRequirement" })
            {
                Type type = AccessTools.TypeByName(name);
                FieldInfo field = type == null ? null : AccessTools.Field(type, "bodies");
                MethodInfo load = type == null ? null : AccessTools.DeclaredMethod(type, "OnLoadFromConfig");
                if (field == null || load == null || !typeof(IEnumerable<CelestialBody>).IsAssignableFrom(field.FieldType))
                {
                    Debug.LogWarning($"[LocalFixes] ReStrategiaBodyLists: {name}'s bodies or OnLoadFromConfig not found; not patched");
                    continue;
                }
                BodyFields[type] = field;
                harmony.Patch(load, postfix: new HarmonyMethod(typeof(ReStrategiaBodyLists), nameof(Postfix)));
                patched.Add(type.Name);
            }
            if (patched.Count > 0)
                Debug.Log($"[LocalFixes] ReStrategiaBodyLists: patched {string.Join(", ", patched)}.OnLoadFromConfig");
        }

        private static void Postfix(object __instance, MethodBase __originalMethod)
        {
            if (!BodyFields.TryGetValue(__originalMethod.DeclaringType, out FieldInfo field)) return;
            try
            {
                if (field.GetValue(__instance) is IEnumerable<CelestialBody> bodies && !(bodies is List<CelestialBody>))
                    field.SetValue(__instance, bodies.ToList());
            }
            catch (Exception e)
            {
                // Left as ReStrategia had it: slow, but working.
                Debug.LogWarning($"[LocalFixes] ReStrategiaBodyLists: couldn't list a requirement's bodies: {e.Message}");
            }
        }
    }
}
