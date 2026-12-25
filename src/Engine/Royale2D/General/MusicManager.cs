using SFML.Audio;
using SFML.System;
using Shared;
using System.Globalization;

namespace Royale2D
{
    public class MusicData
    {
        public string name;
        public bool playOnce;
        public bool hasLoopPoints;
        public float loopStartPos;  // In seconds
        public float loopEndPos;    // In seconds
        public float volume;
        FilePath musicFilePath;
        bool loopEndAtFileEnd;

        public MusicData(FilePath musicFilePath)
        {
            this.musicFilePath = musicFilePath;

            string fileNameNoVolume = AudioFileName.StripVolume(musicFilePath.fileNameNoExt, out float fileVolume);
            // Music streams from disk so its samples can't be scaled up like sounds. The music export bakes volumes above 100% into
            // the file (see src/AudioFileAdjuster), so only music from elsewhere (i.e. a map's) plays them at 100%
            volume = Math.Min(fileVolume, 1);

            name = fileNameNoVolume.Split('.')[0];
            playOnce = AudioFileName.playOnceMusicNames.Contains(name);
            hasLoopPoints = AudioFileName.TryGetMusicLoopPoints(fileNameNoVolume, out loopStartPos, out loopEndPos);
            if (!hasLoopPoints && AudioFileName.TryGetMusicLoopStart(fileNameNoVolume, out loopStartPos))
            {
                hasLoopPoints = true;
                loopEndAtFileEnd = true;
            }
        }

        public Music GetMusic()
        {
            var music = new Music(musicFilePath.fullPath);
            music.Loop = !playOnce;
            if (!playOnce && hasLoopPoints)
            {
                if (loopEndAtFileEnd)
                {
                    // SFML clamps a loop span past the file's end to end exactly on its last sample
                    loopEndPos = music.Duration.AsSeconds();
                    music.LoopPoints = new Music.TimeSpan(Time.FromSeconds(loopStartPos), music.Duration);
                }
                // Only SFML.NET 2.5.1 and later supports LoopPoints feature
                else music.LoopPoints = new Music.TimeSpan(Time.FromSeconds(loopStartPos), Time.FromSeconds(loopEndPos - loopStartPos));
            }
            return music;
        }
    }

    // SFML 2.5.1 turns a playing offset into a sample offset with float math that can land mid frame (i.e. on a stereo frame's
    // right sample). Music then never reads exactly up to its loop end, so it plays past it and stops at the file end instead
    // of looping. Always seek music through here, which nudges the time to one SFML converts to a whole frame
    public static class MusicSeeker
    {
        const int maxNudgeMicroseconds = 1000;

        public static void SetPlayingOffset(Music music, float seconds)
        {
            long targetMicroseconds = (long)Math.Round(seconds * 1000000.0);
            for (long nudge = 0; nudge <= maxNudgeMicroseconds; nudge++)
            {
                if (IsWholeFrame(music, targetMicroseconds + nudge))
                {
                    music.PlayingOffset = Time.FromMicroseconds(targetMicroseconds + nudge);
                    return;
                }
                if (IsWholeFrame(music, targetMicroseconds - nudge))
                {
                    music.PlayingOffset = Time.FromMicroseconds(targetMicroseconds - nudge);
                    return;
                }
            }
            music.PlayingOffset = Time.FromMicroseconds(targetMicroseconds);
        }

        // Mirrors SFML's InputSoundFile::seek(Time) float math exactly
        static bool IsWholeFrame(Music music, long microseconds)
        {
            if (microseconds < 0) return false;
            float seconds = microseconds / 1000000f;
            ulong sampleOffset = (ulong)(seconds * music.SampleRate * music.ChannelCount);
            return sampleOffset % music.ChannelCount == 0;
        }

        // Setting loop points makes SFML re-seek to the current position with the same float math, so re-seek it whole
        public static void SetLoopPoints(Music music, float startSeconds, float endSeconds)
        {
            music.LoopPoints = new Music.TimeSpan(Time.FromSeconds(startSeconds), Time.FromSeconds(endSeconds - startSeconds));
            SetPlayingOffset(music, music.PlayingOffset.AsSeconds());
        }
    }

    public class MusicInstance
    {
        public string rawMusicName = "";    // "raw" means can be "overworld.50" meaning play overworld music at 50% volume
        public string musicName = "";
        public Music? music;

        // Disposed, not just dropped, since each Music streams its file on its own thread and holds one of OpenAL's limited sources
        void StopMusic()
        {
            music?.Stop();
            music?.Dispose();
            music = null;
        }
        public MusicData musicData => Assets.musicDatas[musicName];
        public float volumeModifier = 1;
        // From the music's file name. Stacks with volumeModifier, i.e. a ".v50" file played as "overworld.50" is at 25%
        public float fileVolume = 1;

        const int fadeOutFrames = 15;
        public float fadeVolume = 1;
        // Music to switch to once the current music fades out
        string? pendingRawMusicName;

        public MusicInstance()
        {
        }

        // With fadeOut, a change to a different track fades the current one out first. A volume only change (i.e. "overworld" to "overworld.50") never fades
        // startSeconds only applies to a change that cuts in right away, not one that fades out first
        public void ChangeMusic(string newRawMusicName, float externalVolumeModifier, bool fadeOut = false, float startSeconds = 0)
        {
            newRawMusicName ??= "";

            if (fadeOut && music != null && newRawMusicName != rawMusicName)
            {
                if (newRawMusicName == pendingRawMusicName) return;
                if (IsDifferentTrack(newRawMusicName))
                {
                    pendingRawMusicName = newRawMusicName;
                    return;
                }
            }
            pendingRawMusicName = null;

            if (newRawMusicName == "")
            {
                if (rawMusicName == "" && musicName == "" && music == null && volumeModifier == 1) return;
                rawMusicName = "";
                musicName = "";
                volumeModifier = 1;
                fadeVolume = 1;
                StopMusic();
                return;
            }

            if (rawMusicName == newRawMusicName) return;

            (string unresolvedMusicName, float newVolumeModifier) = GetMusicAndVolumeModifier(newRawMusicName);
            string? newMusicName = Assets.ResolveMusicName(unresolvedMusicName);
            if (newMusicName == null)
            {
                rawMusicName = "";
                musicName = "";
                volumeModifier = 1;
                fadeVolume = 1;
                StopMusic();
                return;
            }

            rawMusicName = newRawMusicName;
            volumeModifier = newVolumeModifier;

            if (musicName != newMusicName)
            {
                musicName = newMusicName;
                fadeVolume = 1;
                StopMusic();
                music = musicData.GetMusic();
                fileVolume = musicData.volume;
                UpdateVolume(externalVolumeModifier);
                music.Play();
                // SFML ignores seeks on stopped music, so this has to come after playing it
                if (startSeconds > 0) MusicSeeker.SetPlayingOffset(music, startSeconds);
            }
            else
            {
                UpdateVolume(externalVolumeModifier);
            }
        }

        bool IsDifferentTrack(string newRawMusicName)
        {
            if (newRawMusicName == "") return true;
            string? newMusicName = Assets.ResolveMusicName(GetMusicAndVolumeModifier(newRawMusicName).Item1);
            return newMusicName != musicName;
        }

        public void Update(float externalVolumeModifier)
        {
            if (pendingRawMusicName != null)
            {
                fadeVolume -= 1f / fadeOutFrames;
                if (fadeVolume <= 0)
                {
                    ChangeMusic(pendingRawMusicName, externalVolumeModifier);
                }
            }
            else if (fadeVolume < 1)
            {
                // The fade was cancelled by going back to the current music, so bring it back up
                fadeVolume = Math.Min(1, fadeVolume + 1f / fadeOutFrames);
            }
            UpdateVolume(externalVolumeModifier);
        }

        public void UpdateVolume(float externalVolumeModifier)
        {
            if (music != null)
            {
                music.Volume = 100 * fileVolume * volumeModifier * fadeVolume * externalVolumeModifier;
            }
        }

        public (string, float) GetMusicAndVolumeModifier(string rawMusicName)
        {
            string musicToPlay;
            float volumeModifier = 1;
            if (rawMusicName.Contains("."))
            {
                musicToPlay = rawMusicName.Split('.')[0];
                volumeModifier = float.Parse(rawMusicName.Split('.')[1]) / 100f;
            }
            else
            {
                musicToPlay = rawMusicName;
            }

            return (musicToPlay, volumeModifier);
        }

        public void StopIfUnloaded()
        {
            if (musicName != "" && !Assets.musicDatas.ContainsKey(musicName))
            {
                ChangeMusic("", 1);
            }
        }
    }

    public class MusicManager
    {
        static MusicManager? _main;
        public static MusicManager main
        {
            get
            {
                if (_main == null) _main = new MusicManager();
                return _main;
            }
        }

        public MusicInstance musicInstance;

        // Sometimes we want an "overlay" music that plays on top of the current "base", with base being reduced in volume, i.e. twilight move warning music
        public MusicInstance overlayMusicInstance;
        
        public float baseMusicVolumeModifierWhenOverlay = 0.5f;

        // Lowers the base music while something else should be heard over it, i.e. playing the flute
        // 0 to 1, from no ducking to full
        public float duckAmount;
        public float baseMusicVolumeModifierWhenDucked = 0.5f;

        public MusicManager()
        {
            musicInstance = new MusicInstance();
            overlayMusicInstance = new MusicInstance();
        }

        public void Update()
        {
            musicInstance.Update(GetVolumeModifier());
            overlayMusicInstance.Update(GetOverlayVolumeModifier());
        }

        // All the "Change" methods can be safely called every frame. Only on change would something actually happen
        public void ChangeMusic(string rawMusicName, bool fadeOut = false, float startSeconds = 0)
        {
            musicInstance.ChangeMusic(rawMusicName, GetVolumeModifier(), fadeOut, startSeconds);
        }

        public void ChangeOverlayMusic(string rawOverlayMusicName)
        {
            overlayMusicInstance.ChangeMusic(rawOverlayMusicName, GetOverlayVolumeModifier());
        }

        public void StopIfUnloaded()
        {
            musicInstance.StopIfUnloaded();
            overlayMusicInstance.StopIfUnloaded();
        }

        public void PlayMainMenuMusic()
        {
            duckAmount = 0;
            ChangeOverlayMusic("");
            ChangeMusic("fairy_fountain");
        }

        private float GetVolumeModifier()
        {
            if (Debug.main?.disableMusic == true && !Debug.main.musicLoopAdjustMode) return 0;
            float baseModifier = 1;
            if (overlayMusicInstance.musicName != "") baseModifier *= baseMusicVolumeModifierWhenOverlay;
            baseModifier *= 1 - duckAmount * (1 - baseMusicVolumeModifierWhenDucked);
            return baseModifier * Options.main.musicVolume / 100f;
        }

        private float GetOverlayVolumeModifier()
        {
            if (Debug.main?.disableMusic == true) return 0;
            return Options.main.musicVolume / 100f;
        }
    }
}
