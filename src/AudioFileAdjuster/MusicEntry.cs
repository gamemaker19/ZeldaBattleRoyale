using System.Diagnostics.CodeAnalysis;
using SFML.Audio;
using SFML.Graphics;
using SFML.System;

namespace AudioFileAdjuster;

public class MusicEntry : IFocusable
{
    public const float minLoopLengthSeconds = 0.1f;
    // SFML's reported position can briefly read slightly past the loop end right as it loops on its own
    const float loopOvershootToleranceSeconds = 0.05f;
    const int waveformBucketCount = 4096;
    const float handleWidth = 20;
    const float handleHeight = 20;

    // Only one track's matcher is kept at a time since it holds the whole decoded track
    static LoopMatcher? loopMatcher;
    static MusicEntry? loopMatcherOwner;

    public string fullPath;
    public string displayName;
    public Music music;
    public float durationSeconds;
    public float loopStartSeconds;
    public float loopEndSeconds;
    // Only used for playback here. Kept in the file name as is on export
    public float volume;

    // Music streams from memory rather than the file, since Windows can't rename a file that's open for streaming
    byte[] fileBytes;
    MemoryStream fileStream;
    bool hadLoopPoints;
    float[] waveformPeaks;
    VertexArray waveformVertices = new(PrimitiveType.Lines);
    float waveformBuiltWidth;
    float waveformBuiltHeight;
    object loopStartDragOwner = new();
    object loopEndDragOwner = new();
    object playheadDragOwner = new();
    float markerGrabOffsetX;
    string statusText = "";
    bool wantsToPlay;

    public MusicEntry(string fullPath, float[] waveformPeaks)
    {
        SetPath(fullPath);
        this.waveformPeaks = waveformPeaks;
        fileBytes = File.ReadAllBytes(fullPath);
        fileStream = new MemoryStream(fileBytes, false);
        music = new Music(fileStream) { Loop = true };
        durationSeconds = music.Duration.AsSeconds();

        var fileName = new AudioFileName(Path.GetFileName(fullPath));
        volume = fileName.volumePercent / 100f;
        music.Volume = Math.Min(volume, 1) * 100;
        hadLoopPoints = fileName.TryGetLoopPoints(out float start, out float end);
        loopEndSeconds = hadLoopPoints ? Math.Min(end, durationSeconds) : durationSeconds;
        loopStartSeconds = hadLoopPoints ? Math.Clamp(start, 0, loopEndSeconds - minLoopLengthSeconds) : 0;
        ApplyLoopPoints();
    }

    [MemberNotNull(nameof(fullPath), nameof(displayName))]
    public void SetPath(string fullPath)
    {
        this.fullPath = fullPath;
        string parentFolder = Path.GetFileName(Path.GetDirectoryName(fullPath)) ?? "";
        displayName = parentFolder + "/" + Path.GetFileName(fullPath);
    }

    // The file name with the current settings. Differs from the actual name when there are changes to export
    public string GetExportFileName()
    {
        var fileName = new AudioFileName(Path.GetFileName(fullPath));
        if (hadLoopPoints || loopStartSeconds != 0 || loopEndSeconds != durationSeconds)
        {
            fileName.SetLoopPoints(loopStartSeconds, loopEndSeconds);
        }
        return fileName.Build();
    }

    public bool IsDirty()
    {
        return GetExportFileName() != Path.GetFileName(fullPath);
    }

    // Called after the file was renamed on export, which is when the new loop points become the saved ones
    public void OnExported(string newFullPath)
    {
        SetPath(newFullPath);
        hadLoopPoints = new AudioFileName(Path.GetFileName(newFullPath)).TryGetLoopPoints(out _, out _);
    }

    public void TogglePlay()
    {
        if (music.Status == SoundStatus.Playing)
        {
            music.Pause();
            wantsToPlay = false;
        }
        else
        {
            music.Play();
            wantsToPlay = true;
            Focus.SetFocus(this);
        }
    }

    // SFML only loops when its read position lands exactly on the loop end. That misses if playback is ever past the end
    // (seeking there, or moving the end marker behind the playhead), and a file decoding fewer samples than it reports
    // can stop outright. So enforce the loop here too. Runs every frame, even when the row is scrolled off-screen
    public void UpdateLoop()
    {
        if (!wantsToPlay) return;
        if (music.Status == SoundStatus.Stopped)
        {
            Seek(loopStartSeconds);
            music.Play();
        }
        else if (music.Status == SoundStatus.Playing && music.PlayingOffset.AsSeconds() > loopEndSeconds + loopOvershootToleranceSeconds)
        {
            Seek(loopStartSeconds);
        }
    }

    // Moves the loop end to match the loop start, or the start to match the end. Pressing again with the same anchor
    // cycles to the next best match
    public void MatchLoopPoint(bool moveEnd)
    {
        if (loopMatcherOwner != this || loopMatcher == null)
        {
            using var buffer = new SoundBuffer(fileBytes);
            loopMatcher = new LoopMatcher(buffer.Samples, buffer.ChannelCount, buffer.SampleRate);
            loopMatcherOwner = this;
        }
        float anchorSeconds = moveEnd ? loopStartSeconds : loopEndSeconds;
        if (loopMatcher.anchorSeconds != anchorSeconds || loopMatcher.anchorIsStart != moveEnd)
        {
            loopMatcher.FindMatches(anchorSeconds, moveEnd, minLoopLengthSeconds);
        }

        string key = moveEnd ? "E" : "Shift+E";
        int matchCount = loopMatcher.matches.Count;
        if (matchCount == 0)
        {
            statusText = $"{key}: no match (best {loopMatcher.bestScore:0.00})";
            return;
        }

        loopMatcher.currentIndex = (loopMatcher.currentIndex + 1) % matchCount;
        (float seconds, float score) = loopMatcher.Refine(loopMatcher.currentIndex);
        if (moveEnd) loopEndSeconds = Math.Clamp(seconds, loopStartSeconds + minLoopLengthSeconds, durationSeconds);
        else loopStartSeconds = Math.Clamp(seconds, 0, loopEndSeconds - minLoopLengthSeconds);
        ApplyLoopPoints();
        float movedSeconds = moveEnd ? loopEndSeconds : loopStartSeconds;
        statusText = $"{key}: match {loopMatcher.currentIndex + 1}/{matchCount} at {movedSeconds:0.000}s ({score:0.00})";
    }

    // Pitch is the only speed control SFML has, so this also shifts pitch
    public void SetSpeed(float speed)
    {
        music.Pitch = speed;
    }

    public void Draw(float x, float y, float width, float height)
    {
        float pad = Program.cellInnerPadding;
        var bounds = new FloatRect(x, y, width, height);
        Focus.UpdateClickFocus(this, bounds);
        DrawHelpers.DrawRect(x, y, width, height, DrawHelpers.cellColor);
        float playSeconds = music.PlayingOffset.AsSeconds();
        string header = $"{displayName}    {playSeconds:0.000}s / {durationSeconds:0.000}s    loop: {loopStartSeconds:0.000}s - {loopEndSeconds:0.000}s    {statusText}";
        DrawHelpers.DrawText(header, x + pad, y + pad, IsDirty() ? DrawHelpers.dirtyTextColor : DrawHelpers.textColor);

        float graphTop = y + pad + DrawHelpers.fontSize + pad + handleHeight;
        float graphBottom = y + height - pad - handleHeight;
        float graphHeight = graphBottom - graphTop;

        float buttonSize = 32;
        var buttonRect = new FloatRect(x + pad, graphTop + (graphHeight - buttonSize) / 2, buttonSize, buttonSize);
        if (DrawHelpers.Button(buttonRect)) TogglePlay();
        if (music.Status == SoundStatus.Playing) DrawHelpers.DrawPauseIcon(buttonRect, DrawHelpers.textColor);
        else DrawHelpers.DrawPlayIcon(buttonRect, DrawHelpers.textColor);

        float graphLeft = buttonRect.Left + buttonSize + pad * 2;
        float graphWidth = Math.Max(1, x + width - pad - handleWidth - graphLeft);
        var graphRect = new FloatRect(graphLeft, graphTop, graphWidth, graphHeight);
        DrawHelpers.DrawRect(graphLeft, graphTop, graphWidth, graphHeight, DrawHelpers.graphColor);
        if (graphWidth != waveformBuiltWidth || graphHeight != waveformBuiltHeight)
        {
            RebuildWaveform(graphWidth, graphHeight);
        }
        DrawHelpers.DrawVertices(waveformVertices, graphLeft, graphTop);

        bool startReleased = UpdateMarkerDrag(loopStartDragOwner, ref loopStartSeconds, 0, loopEndSeconds - minLoopLengthSeconds, graphRect);
        bool endReleased = UpdateMarkerDrag(loopEndDragOwner, ref loopEndSeconds, loopStartSeconds + minLoopLengthSeconds, durationSeconds, graphRect);
        if (startReleased || endReleased) ApplyLoopPoints();
        DrawMarker(loopStartSeconds, graphRect, true);
        DrawMarker(loopEndSeconds, graphRect, false);

        // The playhead follows the mouse while dragged, but only seeks on click and release since seeking a stream every frame stutters
        bool startedPlayheadDrag = Input.TryStartDrag(playheadDragOwner, graphRect);
        if (Input.IsDragging(playheadDragOwner))
        {
            playSeconds = Math.Clamp((Input.mousePos.X - graphLeft) / graphWidth, 0, 1) * durationSeconds;
            if (startedPlayheadDrag || !Input.mouseDown) Seek(playSeconds);
        }
        DrawHelpers.DrawRect(SecondsToX(playSeconds, graphRect) - 1, graphTop, 2, graphHeight, DrawHelpers.playheadColor);
        Focus.DrawOutlineIfFocused(this, bounds);
    }

    // Returns true on the frame the drag is released
    bool UpdateMarkerDrag(object owner, ref float seconds, float minSeconds, float maxSeconds, FloatRect graphRect)
    {
        foreach (FloatRect handle in GetHandleRects(seconds, graphRect, owner == loopStartDragOwner))
        {
            if (Input.TryStartDrag(owner, handle)) markerGrabOffsetX = Input.mousePos.X - SecondsToX(seconds, graphRect);
        }
        if (!Input.IsDragging(owner)) return false;

        // Moves by the mouse's delta from where the handle was grabbed, so clicking off center doesn't jump the marker
        float mouseSeconds = (Input.mousePos.X - markerGrabOffsetX - graphRect.Left) / graphRect.Width * durationSeconds;
        seconds = Math.Min(Math.Max(mouseSeconds, minSeconds), maxSeconds);
        return !Input.mouseDown;
    }

    void DrawMarker(float seconds, FloatRect graphRect, bool isStart)
    {
        DrawHelpers.DrawRect(SecondsToX(seconds, graphRect) - 1, graphRect.Top, 2, graphRect.Height, DrawHelpers.loopMarkerColor);
        foreach (FloatRect handle in GetHandleRects(seconds, graphRect, isStart))
        {
            DrawHelpers.DrawRect(handle.Left, handle.Top, handle.Width, handle.Height, DrawHelpers.loopMarkerColor);
        }
    }

    // Start handles extend left of the marker and end handles extend right, so they can't overlap and block each other
    FloatRect[] GetHandleRects(float seconds, FloatRect graphRect, bool isStart)
    {
        float markerX = SecondsToX(seconds, graphRect);
        float left = isStart ? markerX - handleWidth : markerX;
        return
        [
            new FloatRect(left, graphRect.Top - handleHeight, handleWidth, handleHeight),
            new FloatRect(left, graphRect.Top + graphRect.Height, handleWidth, handleHeight),
        ];
    }

    float SecondsToX(float seconds, FloatRect graphRect)
    {
        if (durationSeconds <= 0) return graphRect.Left;
        return graphRect.Left + seconds / durationSeconds * graphRect.Width;
    }

    void ApplyLoopPoints()
    {
        music.LoopPoints = new Music.TimeSpan(Time.FromSeconds(loopStartSeconds), Time.FromSeconds(loopEndSeconds - loopStartSeconds));
        // SFML re-seeks to the current position when loop points change, which can land mid frame too
        if (music.Status != SoundStatus.Stopped) AudioHelpers.SetPlayingOffset(music, music.PlayingOffset.AsSeconds());
    }

    public void SeekToFraction(float fraction)
    {
        Seek(fraction * durationSeconds);
    }

    void Seek(float seconds)
    {
        // SFML ignores offset changes on a stopped stream, so put it in the paused state first
        if (music.Status == SoundStatus.Stopped)
        {
            music.Play();
            music.Pause();
        }
        AudioHelpers.SetPlayingOffset(music, seconds);
    }

    public static float[] ComputePeaks(short[] samples)
    {
        var peaks = new float[waveformBucketCount];
        if (samples.Length == 0) return peaks;
        for (int i = 0; i < samples.Length; i++)
        {
            int bucket = (int)((long)i * waveformBucketCount / samples.Length);
            float amplitude = Math.Abs(samples[i] / 32768f);
            if (amplitude > peaks[bucket]) peaks[bucket] = amplitude;
        }
        return peaks;
    }

    void RebuildWaveform(float width, float height)
    {
        waveformVertices.Clear();
        int columns = Math.Max(1, (int)width);
        float centerY = height / 2;
        for (int column = 0; column < columns; column++)
        {
            int startBucket = column * waveformBucketCount / columns;
            int endBucket = Math.Max(startBucket + 1, (column + 1) * waveformBucketCount / columns);
            float peak = 0;
            for (int bucket = startBucket; bucket < endBucket; bucket++)
            {
                peak = Math.Max(peak, waveformPeaks[bucket]);
            }
            float halfHeight = peak * height / 2;
            waveformVertices.Append(new Vertex(new Vector2f(column + 0.5f, centerY - halfHeight), DrawHelpers.waveformColor));
            waveformVertices.Append(new Vertex(new Vector2f(column + 0.5f, centerY + halfHeight), DrawHelpers.waveformColor));
        }
        waveformBuiltWidth = width;
        waveformBuiltHeight = height;
    }
}
