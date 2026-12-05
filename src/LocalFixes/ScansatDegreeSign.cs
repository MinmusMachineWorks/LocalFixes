using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// Puts back the degree signs in SCANsat's FOV readouts (the part tooltip's "FOV: 3.5°" and the
    /// scanner's).
    ///
    /// SCANsat's SCANsat.cs stores "°" as the single Windows-1252 byte 0xB0 (source fix:
    /// KSPModStewards/SCANsat#472). The
    /// compiler reads it as UTF-8, where that byte is invalid, so every such string literal is
    /// compiled with U+FFFD (the replacement character), which KSP's fonts draw as a box.
    ///
    /// At startup, before parts are compiled (the editor caches part tooltips then), each method in
    /// the assemblies listed in <see cref="Assemblies"/> is scanned for <c>ldstr</c> instructions
    /// whose string contains U+FFFD. Only those methods get a transpiler, which swaps U+FFFD for
    /// U+00B0 in their string literals. If SCANsat isn't installed, or a release has fixed its
    /// sources, nothing matches and nothing is patched.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class ScansatDegreeSign : MonoBehaviour
    {
        private static readonly string[] Assemblies = { "SCANsat", "SCANsat.Unity" };
        private const char Bad = '�';
        private const char Degree = '°';

        private const BindingFlags AllDeclared =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private void Awake()
        {
            try
            {
                Apply();
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalFixes] ScansatDegreeSign: {e}");
            }
            Destroy(this);
        }

        private static void Apply()
        {
            var harmony = new Harmony("LocalFixes.ScansatDegreeSign");
            var transpiler = new HarmonyMethod(typeof(ScansatDegreeSign), nameof(Transpiler));
            int patched = 0;

            foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
            {
                if (!Assemblies.Contains(loaded.name)) continue;
                foreach (MethodBase method in MethodsOf(loaded.assembly))
                {
                    if (!HasBadLiteral(method)) continue;
                    try
                    {
                        harmony.Patch(method, transpiler: transpiler);
                        patched++;
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[LocalFixes] ScansatDegreeSign: can't patch {method.DeclaringType}.{method.Name}: {e.Message}");
                    }
                }
            }

            if (patched > 0) Debug.Log($"[LocalFixes] ScansatDegreeSign: fixed the degree sign in {patched} SCANsat methods");
        }

        private static IEnumerable<MethodBase> MethodsOf(Assembly assembly)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types.Where(t => t != null).ToArray();
            }

            foreach (Type type in types)
            {
                if (type.ContainsGenericParameters) continue;
                foreach (MethodInfo m in type.GetMethods(AllDeclared))
                    if (!m.IsAbstract && !m.ContainsGenericParameters) yield return m;
                foreach (ConstructorInfo c in type.GetConstructors(AllDeclared))
                    yield return c;
            }
        }

        // ldstr is opcode 0x72 followed by a user-string token (table 0x70). Scanning the raw bytes
        // can hit an operand that happens to look like one; that only costs a patch that changes
        // nothing.
        private static bool HasBadLiteral(MethodBase method)
        {
            byte[] il;
            try
            {
                il = method.GetMethodBody()?.GetILAsByteArray();
            }
            catch
            {
                return false;
            }
            if (il == null) return false;

            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x72 || il[i + 4] != 0x70) continue;
                int token = BitConverter.ToInt32(il, i + 1);
                try
                {
                    if (method.Module.ResolveString(token).IndexOf(Bad) >= 0) return true;
                }
                catch
                {
                    // not a real string token
                }
            }
            return false;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction ins in instructions)
            {
                if (ins.opcode == OpCodes.Ldstr && ins.operand is string s && s.IndexOf(Bad) >= 0)
                    ins.operand = s.Replace(Bad, Degree);
                yield return ins;
            }
        }
    }
}
