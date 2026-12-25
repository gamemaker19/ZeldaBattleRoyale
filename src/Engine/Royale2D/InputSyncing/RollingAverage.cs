namespace Royale2D
{
    // Average of the last N samples, without allocating per sample
    public class RollingAverage
    {
        readonly int[] samples;
        int count;
        int nextIndex;
        int sum;

        public RollingAverage(int size)
        {
            samples = new int[size];
        }

        public bool isFull => count == samples.Length;
        public float average => count == 0 ? 0 : (float)sum / count;

        public void Add(int sample)
        {
            if (isFull)
            {
                sum -= samples[nextIndex];
            }
            else
            {
                count++;
            }

            samples[nextIndex] = sample;
            sum += sample;
            nextIndex = (nextIndex + 1) % samples.Length;
        }
    }
}
