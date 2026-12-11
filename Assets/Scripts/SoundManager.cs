using System.Collections.Generic;
using UnityEngine;

namespace tmkoc.robotrescue
{
    /// <summary>
    /// Every voice key below is a "voiceover_title" row in AudioXL/Robot Rescue - Audio Script.xlsx;
    /// RuntimeAudioLoader looks clips up by that exact string. Play* methods return the clip length
    /// (or -1 when missing) so callers can pace the game. All calls are safe without RuntimeAudioLoader
    /// (e.g. when the gameplay scene is opened directly in the editor).
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        [SerializeField] private AudioMapper audioMapper;
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private SFXData[] sfxData;

        public enum SfxType { None, Click, MagnetDown, MetalClick, Thud, Correct, Wrong, Clang, Spare, Warning, Engine, Cheer, Repair, ButtonPress }

        [System.Serializable]
        public class SFXData
        {
            public SfxType type;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 1f;
        }

        // A line that plays on the first event, then only every Nth event and never inside the cooldown.
        private class VoiceThrottle
        {
            private readonly int every;
            private readonly float cooldown;
            private int count;
            private float last = -100f;
            public VoiceThrottle(int every, float cooldown) { this.every = every; this.cooldown = cooldown; }
            public bool Due()
            {
                bool due = count++ % every == 0 && Time.time - last >= cooldown;
                if (due) last = Time.time;
                return due;
            }
            public void Reset() { count = 0; last = -100f; }
        }

        private readonly VoiceThrottle noStickThrottle = new VoiceThrottle(2, 6f);
        private readonly VoiceThrottle emptyThrottle = new VoiceThrottle(2, 6f);
        private readonly VoiceThrottle spareThrottle = new VoiceThrottle(3, 8f);
        private readonly VoiceThrottle notYetThrottle = new VoiceThrottle(1, 4f);
        private readonly VoiceThrottle shutterThrottle = new VoiceThrottle(2, 6f);
        private readonly VoiceThrottle reverseThrottle = new VoiceThrottle(3, 15f);
        private readonly List<int> sfxMatches = new List<int>();
        private readonly Dictionary<SfxType, int> lastSfx = new Dictionary<SfxType, int>();
        private readonly Dictionary<string[], int> lastPick = new Dictionary<string[], int>();

        public void ResetThrottles()
        {
            noStickThrottle.Reset(); emptyThrottle.Reset(); spareThrottle.Reset();
            notYetThrottle.Reset(); shutterThrottle.Reset(); reverseThrottle.Reset();
        }

        #region Music + SFX
        public void PlayBGM()
        {
            if (bgmSource == null || bgmSource.clip == null || bgmSource.isPlaying) return;
            bgmSource.Play();
        }
        public void StopBGM() { if (bgmSource != null) bgmSource.Stop(); }

        // A type may have several entries; one is picked at random, never the same twice in a row.
        public void PlaySFX(SfxType type)
        {
            if (sfxSource == null || sfxData == null) return;
            sfxMatches.Clear();
            for (int i = 0; i < sfxData.Length; i++)
                if (sfxData[i] != null && sfxData[i].type == type && sfxData[i].clip != null) sfxMatches.Add(i);
            if (sfxMatches.Count == 0) return;
            lastSfx.TryGetValue(type, out int last);
            int pick = sfxMatches[Random.Range(0, sfxMatches.Count)];
            if (sfxMatches.Count > 1 && pick == last)
                pick = sfxMatches[(sfxMatches.IndexOf(pick) + 1) % sfxMatches.Count];
            lastSfx[type] = pick;
            sfxSource.PlayOneShot(sfxData[pick].clip, sfxData[pick].volume);
        }
        #endregion

        #region Voice
        private static RuntimeAudioLoader Loader => RuntimeAudioLoader.Instance;

        public bool IsVoicePlaying => Loader != null && Loader._commonAudioSource != null && Loader._commonAudioSource.isPlaying;

        public void StopVoice()
        {
            if (Loader != null) Loader.StopCommonAudioSource();
        }

        private float Play(string key)
        {
            if (Loader == null || string.IsNullOrEmpty(key)) return -1f;
            return Loader.PlayRuntimeAudio(key);
        }

        private float PlayRandom(string[] keys)
        {
            if (keys == null || keys.Length == 0) return -1f;
            lastPick.TryGetValue(keys, out int last);
            int pick = Random.Range(0, keys.Length);
            if (keys.Length > 1 && pick == last) pick = (pick + 1) % keys.Length;
            lastPick[keys] = pick;
            return Play(keys[pick]);
        }

        // Low-priority lines never cut a line that is already playing.
        private float PlayIfQuiet(string[] keys) => IsVoicePlaying ? -1f : PlayRandom(keys);

        public float PlayIntroSlide(int slideIndex)
        {
            if (slideIndex < 0 || slideIndex >= audioMapper.introSlides.Length) return -1f;
            return Play(audioMapper.introSlides[slideIndex]);
        }

        // One merged line per level: the story beat + the objective. Never says a level number.
        public float PlayLevelIntro(int levelIndex)
        {
            if (levelIndex < 0 || levelIndex >= audioMapper.levelIntros.Length) return -1f;
            return Play(audioMapper.levelIntros[levelIndex]);
        }

        // Replay button: the level intro, or "We need the <part> now" when the repair order matters.
        public float PlayCurrentPrompt(int levelIndex, bool ordered, PartType currentTarget)
        {
            if (ordered && currentTarget != PartType.None) return Play(CurrentKey(currentTarget));
            return PlayLevelIntro(levelIndex);
        }

        public float PlayFirstStick() => Play(audioMapper.firstStick);
        public float PlayNoStick() => noStickThrottle.Due() ? PlayRandom(audioMapper.noStick) : -1f;
        public float PlayEmptyPickup() => emptyThrottle.Due() ? PlayIfQuiet(audioMapper.emptyPickup) : -1f;
        public float PlaySpare() => spareThrottle.Due() ? PlayRandom(audioMapper.spare) : -1f;
        public float PlayFitted(PartType part) => Play(FittedKey(part));
        public float PlayNotYet(PartType currentTarget) => notYetThrottle.Due() ? Play(NotYetKey(currentTarget)) : -1f;
        public float PlayShutterClosed() => shutterThrottle.Due() ? PlayRandom(audioMapper.shutterClosed) : -1f;
        public float PlayReverseWarning() => reverseThrottle.Due() ? PlayIfQuiet(audioMapper.reverseWarning) : -1f;
        public float PlayLeadHint() => Play(audioMapper.leadHint);
        public float PlayIdle() => PlayIfQuiet(audioMapper.idle);
        public float PlayRescue() => PlayRandom(audioMapper.rescue);
        public float PlayLevelOutro() => PlayRandom(audioMapper.levelOutros);
        public float PlayFinalOutro() => Play(audioMapper.outro);
        // Shared Playschool lines (common audio, not in this game's sheet).
        public void PlayTimeUp() { if (Loader != null) Loader.PlaytimesupAudioClip(); }
        public void PlayRetry() { if (Loader != null) Loader.PlayRetryAudioClip(); }

        private string FittedKey(PartType part)
        {
            switch (part)
            {
                case PartType.Axle: return audioMapper.fittedAxle;
                case PartType.Gear: return audioMapper.fittedGear;
                case PartType.Bracket: return audioMapper.fittedBracket;
                case PartType.Bolt: return audioMapper.fittedBolt;
                default: return null;
            }
        }
        private string NotYetKey(PartType currentTarget)
        {
            switch (currentTarget)
            {
                case PartType.Axle: return audioMapper.notYetAxle;
                case PartType.Gear: return audioMapper.notYetGear;
                case PartType.Bracket: return audioMapper.notYetBracket;
                case PartType.Bolt: return audioMapper.notYetBolt;
                default: return null;
            }
        }
        private string CurrentKey(PartType currentTarget)
        {
            switch (currentTarget)
            {
                case PartType.Axle: return audioMapper.currentAxle;
                case PartType.Gear: return audioMapper.currentGear;
                case PartType.Bracket: return audioMapper.currentBracket;
                case PartType.Bolt: return audioMapper.currentBolt;
                default: return null;
            }
        }
        #endregion
    }

    [System.Serializable]
    public class AudioMapper
    {
        public string[] introSlides = { "slide1", "slide2", "slide3", "slide4" };
        public string[] levelIntros = { "levelintro1", "levelintro2", "levelintro3", "levelintro4", "levelintro5" };
        public string firstStick = "firststick";
        public string[] noStick = { "nostick1", "nostick2", "nostick3" };
        public string[] emptyPickup = { "emptypickup1", "emptypickup2" };
        public string[] spare = { "spare1", "spare2" };
        public string fittedAxle = "fitted_axle";
        public string fittedGear = "fitted_gear";
        public string fittedBracket = "fitted_bracket";
        public string fittedBolt = "fitted_bolt";
        public string notYetAxle = "notyet_axle";
        public string notYetGear = "notyet_gear";
        public string notYetBracket = "notyet_bracket";
        public string notYetBolt = "notyet_bolt";
        public string currentAxle = "current_axle";
        public string currentGear = "current_gear";
        public string currentBracket = "current_bracket";
        public string currentBolt = "current_bolt";
        public string[] shutterClosed = { "shutterclosed1", "shutterclosed2" };
        public string[] reverseWarning = { "reverse1", "reverse2" };
        public string leadHint = "leadhint";
        public string[] idle = { "idle1", "idle2", "idle3" };
        public string[] rescue = { "rescue1", "rescue2", "rescue3" };
        public string[] levelOutros = { "levelout1", "levelout2", "levelout3" };
        public string outro = "finaloutro";
    }
}
