using UnityEngine;

namespace LocalFixes
{
    /// <summary>
    /// Re-applies KSP's master volume once the main menu loads.
    ///
    /// Blackrack's EVE (Atmosphere.dll, AudioSettingsStartupHandler) raises Unity's real-voice
    /// count with AudioSettings.Reset while the game loads. That restarts the audio engine, which
    /// loses KSP's master volume, so the menu music plays at full volume until settings are applied
    /// again (Settings > Accept). AudioListener.volume still reads back the old value afterwards, so
    /// it can't be used to tell whether the fix is needed: the volume is always set, which pushes it
    /// to the new engine. KSP applies the master volume with exactly this line
    /// (GameSettings.ApplySettings).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class RestoreMasterVolume : MonoBehaviour
    {
        private void Start()
        {
            AudioListener.volume = GameSettings.MASTER_VOLUME;
            Debug.Log($"[LocalFixes] re-applied master volume {GameSettings.MASTER_VOLUME:F2}");
        }
    }
}
