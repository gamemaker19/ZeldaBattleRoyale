using System.Diagnostics.CodeAnalysis;
using SFML.Audio;
using SFML.Graphics;
using SFML.System;

namespace AudioFileAdjuster;

public class SoundEntry : IFocusable
{
    public string fullPath;
    public string displayName;
    public SoundBuffer buffer;
    public Sound sound;
    public float durationSeconds;
    public float averageVolume;
    // Loudest the sound can be made without clipping
    public float maxVolume;
    public float volume = 1;

    string fittedName;
    bool wasPlayingBeforeDrag;
    object playbackDragOwner = new();
    object volumeDragOwner = new();

    public SoundEntry(string fullPath)
    {
        Load(fullPath);
    }

    [MemberNotNull(nameof(fullPath), nameof(displayName), nameof(fittedName), nameof(buffer), nameof(sound))]
    void Load(string fullPath)
    {
        SetPath(fullPath);
        volume = new AudioFileName(Path.GetFileName(fullPath)).volumePercent / 100f;

        short[] samples;
        uint channelCount;
        uint sampleRate;
        using (var decoded = new SoundBuffer(fullPath))
        {
            channelCount = decoded.ChannelCount;
            sampleRate = decoded.SampleRate;
            samples = decoded.Samples;
        }

        averageVolume = Shared.AudioLoudness.GetAverageVolume(samples, channelCount, sampleRate);
        maxVolume = Shared.AudioLoudness.GetMaxVolume(samples);

        // SFML can't play a sound louder than its samples (OpenAL clamps gain at 1). So the buffer is pre-scaled to the
        // loudest it can go without clipping, and any volume up to that is then just a gain reduction SFML applies live
        buffer = new SoundBuffer(AudioHelpers.Scale(samples, maxVolume), channelCount, sampleRate);
        sound = new Sound(buffer);
        durationSeconds = buffer.Duration.AsSeconds();
        UpdateSoundVolume();
    }

    [MemberNotNull(nameof(fullPath), nameof(displayName), nameof(fittedName))]
    public void SetPath(string fullPath)
    {
        this.fullPath = fullPath;
        string parentFolder = Path.GetFileName(Path.GetDirectoryName(fullPath)) ?? "";
        displayName = parentFolder + "/" + Path.GetFileName(fullPath);
        fittedName = DrawHelpers.FitText(displayName, Program.cellWidth - Program.cellInnerPadding * 2);
    }

    // The file name with the current settings. Differs from the actual name when there are changes to export
    public string GetExportFileName()
    {
        var fileName = new AudioFileName(Path.GetFileName(fullPath));
        fileName.volumePercent = (int)MathF.Round(volume * 100);
        return fileName.Build();
    }

    public bool IsDirty()
    {
        return GetExportFileName() != Path.GetFileName(fullPath);
    }

    public void TogglePlay()
    {
        if (sound.Status == SoundStatus.Playing)
        {
            sound.Pause();
        }
        else
        {
            sound.Play();
            Focus.SetFocus(this);
        }
    }

    // Pitch is the only speed control SFML has, so this also shifts pitch
    public void SetSpeed(float speed)
    {
        sound.Pitch = speed;
    }

    public void Draw(float x, float y, float width, float height)
    {
        float pad = Program.cellInnerPadding;
        float lineHeight = DrawHelpers.fontSize + pad;
        var bounds = new FloatRect(x, y, width, height);
        Focus.UpdateClickFocus(this, bounds);
        DrawHelpers.DrawRect(x, y, width, height, DrawHelpers.cellColor);
        DrawHelpers.DrawText(fittedName, x + pad, y + pad, IsDirty() ? DrawHelpers.dirtyTextColor : DrawHelpers.textColor);

        string volumeText = volume == 1
            ? $"Volume: {averageVolume:0.000}"
            : $"Volume: {averageVolume:0.000} (x {volume:0.00} = {averageVolume * volume:0.000})";
        DrawHelpers.DrawText(volumeText, x + pad, y + pad + lineHeight, DrawHelpers.textColor);

        float buttonSize = 32;
        float trackLeft = x + pad + buttonSize + pad * 2;
        DrawVolumeSlider(x + pad, trackLeft, y + pad + lineHeight * 2 + buttonSize / 2, x + width - pad);

        var buttonRect = new FloatRect(x + pad, y + height - pad - buttonSize, buttonSize, buttonSize);
        if (DrawHelpers.Button(buttonRect)) TogglePlay();
        if (sound.Status == SoundStatus.Playing) DrawHelpers.DrawPauseIcon(buttonRect, DrawHelpers.textColor);
        else DrawHelpers.DrawPlayIcon(buttonRect, DrawHelpers.textColor);

        float trackWidth = x + width - pad * 2 - trackLeft;
        float progress = GetProgress();
        bool released = Slider.Update(playbackDragOwner, trackLeft, trackWidth, buttonRect.Top + buttonSize / 2, ref progress, out bool started);
        if (started)
        {
            wasPlayingBeforeDrag = sound.Status == SoundStatus.Playing;
            sound.Pause();
        }
        if (released)
        {
            Seek(progress);
            if (wasPlayingBeforeDrag) sound.Play();
        }

        Focus.DrawOutlineIfFocused(this, bounds);
    }

    void DrawVolumeSlider(float labelLeft, float trackLeft, float centerY, float right)
    {
        float textY = centerY - DrawHelpers.fontSize * 0.6f;
        DrawHelpers.DrawText("Vol", labelLeft, textY, DrawHelpers.textColor);
        string maxText = $"max {maxVolume:0.00}";
        float maxTextWidth = DrawHelpers.TextWidth(maxText);
        DrawHelpers.DrawText(maxText, right - maxTextWidth, textY, DrawHelpers.textColor);

        float value = Math.Min(volume / maxVolume, 1);
        float trackWidth = right - Program.cellInnerPadding * 2 - maxTextWidth - trackLeft;
        Slider.Update(volumeDragOwner, trackLeft, trackWidth, centerY, ref value, out _);
        if (Input.IsDragging(volumeDragOwner))
        {
            // Rounded to whole percents, which is what the file name stores. Also makes exactly 1 easy to land back on
            volume = Math.Min(MathF.Round(value * maxVolume * 100) / 100, maxVolume);
            UpdateSoundVolume();
        }
    }

    // The buffer is pre-scaled by maxVolume, so this gain brings it back down to the chosen volume
    void UpdateSoundVolume()
    {
        sound.Volume = Math.Min(volume / maxVolume, 1) * 100;
    }

    float GetProgress()
    {
        if (durationSeconds <= 0) return 0;
        return Math.Clamp(sound.PlayingOffset.AsSeconds() / durationSeconds, 0, 1);
    }

    public void SeekToFraction(float fraction)
    {
        Seek(fraction);
    }

    void Seek(float progress)
    {
        // SFML ignores offset changes on a stopped sound, so put it in the paused state first
        if (sound.Status == SoundStatus.Stopped)
        {
            sound.Play();
            sound.Pause();
        }
        sound.PlayingOffset = Time.FromSeconds(progress * durationSeconds);
    }
}
