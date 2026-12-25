using System.Numerics;

namespace AudioFileAdjuster;

// Finds spots in a track whose spectrum over time matches the spectrum around an anchor loop point: earlier spots for a
// start when anchored on the end, later spots for an end when anchored on the start. Spectra are compared rather
// than raw waveforms because repeats in game music often aren't sample identical (notes jitter by a few ms between
// passes), which wrecks waveform correlation over seconds but barely affects the spectrum. Each frame's average level is
// removed, so only the spectral shape (which notes and instruments play) is compared. That keeps fade outs, which most
// ripped tracks end with right after the loop end, from ruining the match, and still works on dense tracks whose loudness
// barely changes. The picked match is then aligned to the exact sample with a short waveform correlation. Holds the whole
// decoded track, so only keep one around at a time
public class LoopMatcher
{
    const int frameMs = 10;
    const int fftSize = 2048;
    const int bandCount = 32;
    const float lowestBandHz = 60;
    const float highestBandHz = 12000;
    // Long enough that repeating bars/beats elsewhere in the track don't match as well as the true loop point
    const int windowMs = 4000;
    const int minOverlapMs = 250;
    const float matchThreshold = 0.6f;
    const int minMatchSeparationMs = 500;
    const float refineRadiusSeconds = 0.005f;
    const float refineWindowSeconds = 0.2f;

    // NaN until matches are first found
    public float anchorSeconds = float.NaN;
    // True when the anchor is the loop start and matches are candidate loop ends
    public bool anchorIsStart;
    public float bestScore = float.MinValue;
    // Distinct matches as (ms, score), in the order E presses visit them
    public List<(int ms, float score)> matches = [];
    public int currentIndex = -1;

    float[] mono;
    uint sampleRate;
    // bandCount values per frame
    float[] features;
    int frameCount;
    int anchorFrame;

    // The spectrum is computed once here, the slow part, so changing the anchor later only redoes the matching
    public LoopMatcher(short[] samples, uint channels, uint sampleRate)
    {
        this.sampleRate = sampleRate;
        mono = ToMono(samples, (int)channels);
        features = ComputeSpectralShape(mono, sampleRate, out frameCount);
    }

    public void FindMatches(float anchorSeconds, bool anchorIsStart, float minLoopLengthSeconds)
    {
        this.anchorSeconds = anchorSeconds;
        this.anchorIsStart = anchorIsStart;
        bestScore = float.MinValue;
        matches.Clear();
        currentIndex = -1;
        anchorFrame = Math.Clamp((int)Math.Round(anchorSeconds * 1000 / frameMs), 0, frameCount);
        int minLoopFrames = (int)(minLoopLengthSeconds * 1000 / frameMs);
        int windowFrames = windowMs / frameMs;
        int availableAfter = frameCount - anchorFrame;

        // Two window placements, each better on different tracks, so E presses alternate between their rankings:
        // - After the anchor only: what a correct loop strictly requires (what plays after the start equals what plays
        //   after the end), but weak when the file has little audio past the end
        // - Centered on the anchor: also compares the intro's lead-in against the loop body's ending. Only a heuristic,
        //   but often right and uses more audio
        var rankings = new List<List<(int ms, float score)>>();
        if (availableAfter >= minOverlapMs / frameMs)
        {
            rankings.Add(FindPlacementMatches(0, Math.Min(windowFrames, availableAfter), minLoopFrames));
        }
        int after = Math.Min(windowFrames / 2, availableAfter);
        int before = Math.Min(windowFrames - after, anchorFrame);
        after = Math.Min(windowFrames - before, availableAfter);
        rankings.Add(FindPlacementMatches(before, after, minLoopFrames));

        for (int rank = 0; rankings.Any(ranking => rank < ranking.Count); rank++)
        {
            foreach (List<(int ms, float score)> ranking in rankings)
            {
                if (rank >= ranking.Count) continue;
                (int ms, float score) match = ranking[rank];
                if (matches.All(existing => Math.Abs(existing.ms - match.ms) >= minMatchSeparationMs)) matches.Add(match);
            }
        }
    }

    // Returns distinct matches for one window placement (in frames), best score first
    List<(int ms, float score)> FindPlacementMatches(int before, int after, int minLoopFrames)
    {
        var result = new List<(int ms, float score)>();
        // Candidate windows must not overlap the anchor's window
        int gap = Math.Max(before + after, minLoopFrames);
        int firstCandidate = anchorIsStart ? anchorFrame + gap : 0;
        int lastCandidate = anchorIsStart ? frameCount - 1 : anchorFrame - gap;
        if (before + after < minOverlapMs / frameMs || lastCandidate < firstCandidate) return result;

        int count = lastCandidate - firstCandidate + 1;
        var scores = new float[count];
        for (int i = 0; i < count; i++)
        {
            scores[i] = Score(firstCandidate + i, before, after);
            bestScore = Math.Max(bestScore, scores[i]);
        }

        // Keep only the best peak within any separation span, so each match is a distinct spot
        var peaks = new List<int>();
        for (int i = 0; i < count; i++)
        {
            if (scores[i] < matchThreshold) continue;
            if (i > 0 && scores[i - 1] > scores[i]) continue;
            if (i < count - 1 && scores[i + 1] >= scores[i]) continue;
            peaks.Add(i);
        }
        peaks.Sort((a, b) => scores[b].CompareTo(scores[a]));
        int minSeparationFrames = minMatchSeparationMs / frameMs;
        foreach (int peak in peaks)
        {
            int frame = firstCandidate + peak;
            if (result.All(match => Math.Abs(match.ms / frameMs - frame) >= minSeparationFrames)) result.Add((frame * frameMs, scores[peak]));
        }
        return result;
    }

    // Aligns a match to the exact sample. Returns the matched loop point in seconds and the match's score
    public (float seconds, float score) Refine(int matchIndex)
    {
        (int ms, float score) = matches[matchIndex];
        int anchorSample = (int)Math.Round(anchorSeconds * sampleRate);
        int center = (int)((long)ms * sampleRate / 1000);
        int radius = (int)(refineRadiusSeconds * sampleRate);
        int window = (int)(refineWindowSeconds * sampleRate);
        int roomAfter = mono.Length - (anchorIsStart ? center + radius : anchorSample);
        bool useAfter = roomAfter >= (long)minOverlapMs * sampleRate / 1000;
        int after = useAfter ? Math.Min(window, roomAfter) : 0;
        int before = useAfter ? 0 : Math.Min(window, anchorSample);

        int bestSample = center;
        float bestWaveScore = float.MinValue;
        int gap = Math.Max(after, 1);
        int first = Math.Max(before, center - radius);
        int last = Math.Min(center + radius, mono.Length - after);
        if (anchorIsStart) first = Math.Max(first, anchorSample + gap);
        else last = Math.Min(last, anchorSample - gap);
        for (int candidate = first; candidate <= last; candidate++)
        {
            ReadOnlySpan<float> anchorWindow = mono.AsSpan(anchorSample - before, before + after);
            ReadOnlySpan<float> candidateWindow = mono.AsSpan(candidate - before, before + after);
            float waveScore = Normalize(Dot(anchorWindow, candidateWindow), Dot(anchorWindow, anchorWindow), Dot(candidateWindow, candidateWindow));
            if (waveScore > bestWaveScore)
            {
                bestWaveScore = waveScore;
                bestSample = candidate;
            }
        }
        return (bestSample / (float)sampleRate, score);
    }

    // Pearson correlation of the two windows' features, with each band's mean over the window removed so static
    // differences in tone don't count. Candidates near the file's start or end compare only the part of the window that fits
    float Score(int candidate, int before, int after)
    {
        int lo = Math.Max(-before, -Math.Min(candidate, anchorFrame));
        int hi = Math.Min(after, frameCount - Math.Max(candidate, anchorFrame));
        int count = hi - lo;
        if (count < minOverlapMs / frameMs) return 0;

        // Per band sums, vectorized across bands since a frame's bands are contiguous
        int lanes = Vector<float>.Count;
        int groups = bandCount / lanes;
        Span<Vector<float>> sums = stackalloc Vector<float>[groups * 5];
        sums.Clear();
        for (int offset = lo; offset < hi; offset++)
        {
            int aIndex = (anchorFrame + offset) * bandCount;
            int bIndex = (candidate + offset) * bandCount;
            for (int group = 0; group < groups; group++)
            {
                var a = new Vector<float>(features, aIndex + group * lanes);
                var b = new Vector<float>(features, bIndex + group * lanes);
                int s = group * 5;
                sums[s] += a;
                sums[s + 1] += b;
                sums[s + 2] += a * a;
                sums[s + 3] += b * b;
                sums[s + 4] += a * b;
            }
        }

        double covariance = 0, varianceA = 0, varianceB = 0;
        for (int group = 0; group < groups; group++)
        {
            int s = group * 5;
            covariance += Vector.Sum(sums[s + 4] - sums[s] * sums[s + 1] / count);
            varianceA += Vector.Sum(sums[s + 2] - sums[s] * sums[s] / count);
            varianceB += Vector.Sum(sums[s + 3] - sums[s + 1] * sums[s + 1] / count);
        }
        if (varianceA <= 1e-6 || varianceB <= 1e-6) return 0;
        return (float)(covariance / Math.Sqrt(varianceA * varianceB));
    }

    // Log energy in log spaced bands per frame, minus the frame's average across bands
    static float[] ComputeSpectralShape(float[] mono, uint sampleRate, out int frameCount)
    {
        int hop = (int)(sampleRate * frameMs / 1000);
        frameCount = mono.Length / hop;
        var result = new float[frameCount * bandCount];

        var bandEdges = new int[bandCount + 1];
        float topHz = Math.Min(highestBandHz, sampleRate / 2f);
        for (int band = 0; band <= bandCount; band++)
        {
            double hz = lowestBandHz * Math.Pow(topHz / lowestBandHz, band / (double)bandCount);
            bandEdges[band] = Math.Min((int)Math.Round(hz * fftSize / sampleRate), fftSize / 2 - bandCount + band);
            if (band > 0) bandEdges[band] = Math.Max(bandEdges[band], bandEdges[band - 1] + 1);
        }

        var hannWindow = new float[fftSize];
        for (int i = 0; i < fftSize; i++)
        {
            hannWindow[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / fftSize);
        }

        var fft = new Fft(fftSize);
        var real = new float[fftSize];
        var imaginary = new float[fftSize];
        for (int frame = 0; frame < frameCount; frame++)
        {
            int start = frame * hop - fftSize / 2;
            for (int i = 0; i < fftSize; i++)
            {
                int sample = start + i;
                real[i] = sample >= 0 && sample < mono.Length ? mono[sample] * hannWindow[i] : 0;
            }
            Array.Clear(imaginary);
            fft.Transform(real, imaginary);

            Span<float> bands = result.AsSpan(frame * bandCount, bandCount);
            float mean = 0;
            for (int band = 0; band < bandCount; band++)
            {
                double energy = 0;
                for (int bin = bandEdges[band]; bin < bandEdges[band + 1]; bin++)
                {
                    energy += real[bin] * real[bin] + imaginary[bin] * imaginary[bin];
                }
                bands[band] = (float)Math.Log10(energy + 1e-6);
                mean += bands[band] / bandCount;
            }
            for (int band = 0; band < bandCount; band++)
            {
                bands[band] -= mean;
            }
        }
        return result;
    }

    static float Normalize(double dot, double energyA, double energyB)
    {
        if (energyA <= 1e-9 || energyB <= 1e-9) return 0;
        return (float)(dot / Math.Sqrt(energyA * energyB));
    }

    static double Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var sum = Vector<float>.Zero;
        int i = 0;
        for (; i <= a.Length - Vector<float>.Count; i += Vector<float>.Count)
        {
            sum += new Vector<float>(a.Slice(i)) * new Vector<float>(b.Slice(i));
        }
        double result = Vector.Dot(sum, Vector<float>.One);
        for (; i < a.Length; i++)
        {
            result += a[i] * b[i];
        }
        return result;
    }

    static float[] ToMono(short[] samples, int channels)
    {
        var mono = new float[samples.Length / channels];
        float scale = 1f / (32768f * channels);
        for (int i = 0; i < mono.Length; i++)
        {
            int sum = 0;
            for (int channel = 0; channel < channels; channel++)
            {
                sum += samples[i * channels + channel];
            }
            mono[i] = sum * scale;
        }
        return mono;
    }
}
