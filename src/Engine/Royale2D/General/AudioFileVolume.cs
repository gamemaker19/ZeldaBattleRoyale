using SFML.Audio;
using Shared;

namespace Royale2D
{
    // A volume read from an audio file name (see Shared.AudioFileName)
    public static class AudioFileVolume
    {
        // For custom files, so a bad one errors on launch rather than mid match. Only opens the file, which is far quicker than decoding it
        public static void CheckPlayable(FilePath filePath)
        {
            try
            {
                new Music(filePath.fullPath).Dispose();
            }
            catch (SFML.LoadingFailedException)
            {
                throw new FatalMessageException($"Audio file '{filePath.fullPath}' couldn't be loaded. Its format isn't supported (i.e. Opus audio in an .ogg file) or it's damaged. Convert it to Ogg Vorbis, or remove it.");
            }
        }

        // SFML can't play a sound louder than its samples, so the volume is baked into the buffer on load. With levelTo, the sound is
        // first scaled to that loudness (see AudioLoudness) as far as it can go without clipping, and volume is relative to that
        public static SoundBuffer LoadSoundBuffer(string fullPath, float volume, float? levelTo = null)
        {
            var soundBuffer = new SoundBuffer(fullPath);
            short[]? samples = null;
            if (levelTo != null)
            {
                samples = soundBuffer.Samples;
                float averageVolume = AudioLoudness.GetAverageVolume(samples, soundBuffer.ChannelCount, soundBuffer.SampleRate);
                if (averageVolume > 0) volume = Math.Min(volume * levelTo.Value / averageVolume, AudioLoudness.GetMaxVolume(samples));
            }
            if (volume == 1) return soundBuffer;

            samples ??= soundBuffer.Samples;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = (short)Math.Clamp(MathF.Round(samples[i] * volume), short.MinValue, short.MaxValue);
            }
            var scaledSoundBuffer = new SoundBuffer(samples, soundBuffer.ChannelCount, soundBuffer.SampleRate);
            soundBuffer.Dispose();
            return scaledSoundBuffer;
        }
    }
}
