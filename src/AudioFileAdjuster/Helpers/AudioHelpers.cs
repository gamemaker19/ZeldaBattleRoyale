using SFML.Audio;
using SFML.System;

namespace AudioFileAdjuster;

public static class AudioHelpers
{
    const int maxSeekNudgeMicroseconds = 1000;
    // Samples at or below this amplitude (about -60 dBFS) count as silence when trimming
    const int silenceThreshold = 33;
    // Shorter silences aren't worth trimming. Also stops an OGG from being re-trimmed (and re-encoded) every load because
    // the lossy re-encode nudged an edge sample back under the threshold
    const float minTrimSeconds = 0.01f;

    // Frame counts of silence at the start and end worth trimming. Zero for both on a fully silent sound
    public static (int startFrames, int endFrames) FindSilence(short[] samples, uint channelCount, uint sampleRate)
    {
        int channels = (int)channelCount;
        int frameCount = samples.Length / channels;
        int firstFrame = 0;
        while (firstFrame < frameCount && IsSilentFrame(samples, firstFrame, channels)) firstFrame++;
        if (firstFrame == frameCount) return (0, 0);
        int lastFrame = frameCount - 1;
        while (lastFrame > firstFrame && IsSilentFrame(samples, lastFrame, channels)) lastFrame--;

        int minFrames = (int)(minTrimSeconds * sampleRate);
        int startFrames = firstFrame >= minFrames ? firstFrame : 0;
        int endFrames = frameCount - 1 - lastFrame;
        return (startFrames, endFrames >= minFrames ? endFrames : 0);
    }

    static bool IsSilentFrame(short[] samples, int frame, int channels)
    {
        for (int channel = 0; channel < channels; channel++)
        {
            if (Math.Abs((int)samples[frame * channels + channel]) > silenceThreshold) return false;
        }
        return true;
    }

    // SFML 2.5.1 turns a playing offset into a sample offset with float math that can land mid frame (i.e. on a stereo frame's
    // right sample). Music then never reads exactly up to its loop end, so it plays past it instead of looping. This nudges the
    // time to one SFML converts to a whole frame
    public static void SetPlayingOffset(Music music, float seconds)
    {
        long targetMicroseconds = (long)Math.Round(seconds * 1000000.0);
        for (long nudge = 0; nudge <= maxSeekNudgeMicroseconds; nudge++)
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

    // Re-encodes the file with new samples, so OGGs lose a bit of quality. Written beside the original first so a failed
    // write can't leave a half written file. Keeps the extension since SFML picks the encoder by it
    public static void OverwriteAudioFile(string path, short[] samples, uint channelCount, uint sampleRate)
    {
        string tempPath = path + ".writing" + Path.GetExtension(path);
        using (var buffer = new SoundBuffer(samples, channelCount, sampleRate))
        {
            if (!buffer.SaveToFile(tempPath)) throw new IOException($"Failed to write audio to {tempPath}");
        }
        File.Move(tempPath, path, true);
    }

    public static short[] Scale(short[] samples, float volume)
    {
        var scaled = new short[samples.Length];
        for (int i = 0; i < scaled.Length; i++)
        {
            scaled[i] = (short)Math.Clamp(MathF.Round(samples[i] * volume), short.MinValue, short.MaxValue);
        }
        return scaled;
    }
}
