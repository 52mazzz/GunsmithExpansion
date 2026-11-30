using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>Vex's Armory neon and ambience. At the armory Sounds/neon_loop.ogg loops quietly and the sign follows it:
    /// Recipes/armory_neon_track.txt gives its brightness 50 times per second of the loop. The background is the armory
    /// lit; ArmoryRecipes.NeonOffOverlay is the same area unlit, with opacity 1 - brightness, so the sign and its light
    /// cut out on each crackle. Sounds/armory_ambience.ogg is registered as the location's ambience.</summary>
    internal static class ArmoryNeon
    {
        public const string AMBIENCE_ID = "gsx_vex_armory";
        private const int SORTING_ORDER = 21;      // just over the background (20)
        private const float NEON_VOLUME = 0.30f;   // of the game's sound effects volume

        private static GameObject sign;
        private static string track;
        private static bool trackRead;

        // MapUIManager.Travel fires ArriveEarly, shows the stage, plays the ambience, then fires ArriveLate; Return hides it,
        // then LeaveLate. These are the only callers of ShowStage / HideStage, so no patch is needed.
        public static void Register()
        {
            ModHook.OnAfterhourArriveEarly += OnArriveEarly;
            ModHook.OnAfterhourArriveLate += OnArriveLate;
            ModHook.OnAfterhourLeaveLate += OnLeave;
        }

        public static void Unregister()
        {
            ModHook.OnAfterhourArriveEarly -= OnArriveEarly;
            ModHook.OnAfterhourArriveLate -= OnArriveLate;
            ModHook.OnAfterhourLeaveLate -= OnLeave;
            Hide();
        }

        /// <summary>Builds Vex's Armory if needed and, at the armory, sets its ambience before the stage shows.</summary>
        private static void OnArriveEarly(string locationId)
        {
            ArmoryRecipes.TryBuild();
            if (locationId == NightShop.LOCATION_ID)
                SetAmbience(ModHelper.GetAfterhourLocation(locationId) as DelegateAfterhourLocation);
        }

        /// <summary>The location is shown: the neon at the armory, none anywhere else.</summary>
        private static void OnArriveLate(string locationId)
        {
            if (locationId == NightShop.LOCATION_ID) Show();
            else Hide();
        }

        private static void OnLeave(string locationId) => Hide();

        public static void Show()
        {
            if (sign != null) return;
            Sprite over = ArmoryRecipes.NeonOffOverlay;
            if (over == null) return;
            sign = new GameObject("GsxVexNeon");
            sign.transform.position = ArmoryRecipes.NeonOffPosition;
            SpriteRenderer sr = sign.AddComponent<SpriteRenderer>();
            sr.sprite = over;
            sr.sortingOrder = SORTING_ORDER;
            sr.color = new Color(1f, 1f, 1f, 0f);          // lit: the background shows it lit

            AddLoop(sign, "neon_loop", NEON_VOLUME);
            sign.AddComponent<NeonFlicker>().Init(Track());
        }

        /// <summary>Mutes the buzz while another sound takes over (the shooting range).</summary>
        public static void Quiet(bool quiet)
        {
            AudioSource src = sign != null ? sign.GetComponent<AudioSource>() : null;
            if (src != null) src.mute = quiet;
        }

        public static void Hide()
        {
            if (sign == null) return;
            Object.Destroy(sign);
            sign = null;
        }

        public static void SetAmbience(DelegateAfterhourLocation loc)
        {
            if (loc == null || loc.ambienceId == AMBIENCE_ID) return;
            if (ModHelper.RegisterAfterhourAmbience(Gsx.MOD_ID, AMBIENCE_ID, "armory_ambience"))
                loc.ambienceId = AMBIENCE_ID;
        }

        /// <summary>A looping sound on the sound effects mixer at volume (x the game's), started at a random point.</summary>
        internal static AudioSource AddLoop(GameObject go, string key, float volume)
        {
            AudioClip clip = Clip(key);
            if (clip == null) return null;
            AudioSource src = go.AddComponent<AudioSource>();
            AudioSource template = AudioManager.Instance != null ? AudioManager.Instance.audioSource2 : null;
            if (template != null) src.outputAudioMixerGroup = template.outputAudioMixerGroup;
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = (template != null ? template.volume : 1f) * volume;
            src.Play();
            src.timeSamples = Random.Range(0, clip.samples);   // a different stretch each visit
            return src;
        }

        private static AudioClip Clip(string key)
        {
            LoadedMod mod = Gsx.Mod;
            if (mod != null && mod.Sounds.TryGetValue(key, out AudioClip clip) && clip != null) return clip;
            Gsx.Log.Warning("Sound " + key + " is not loaded.");
            return null;
        }

        private static string Track()
        {
            if (trackRead) return track;
            trackRead = true;
            string text = ModHelper.ReadModFileText(Gsx.MOD_ID, "Recipes/armory_neon_track.txt");
            if (text == null) { Gsx.Log.Warning("Recipes/armory_neon_track.txt is missing."); return null; }
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length > 0 && line[0] != '#') { track = line; break; }
            }
            return track;
        }
    }

    internal class NeonFlicker : MonoBehaviour
    {
        private const float STEPS = 50f;            // track steps per second
        private SpriteRenderer sr;
        private AudioSource src;
        private string track;
        private float clock;

        public void Init(string t)
        {
            track = t;
            sr = GetComponent<SpriteRenderer>();
            src = GetComponent<AudioSource>();
            clock = Random.Range(0f, 100f);
        }

        private void Update()
        {
            if (sr == null || string.IsNullOrEmpty(track)) return;
            float t;
            if (src != null && src.clip != null && src.isPlaying)
                t = src.timeSamples / (float)src.clip.frequency;
            else
                t = clock += Time.deltaTime;                 // no sound: same pattern, own clock
            int step = (int)(t * STEPS) % track.Length;
            int level = track[step] - '0';
            if (level < 0 || level > 9) level = 9;
            sr.color = new Color(1f, 1f, 1f, 1f - level / 9f);
        }
    }
}
