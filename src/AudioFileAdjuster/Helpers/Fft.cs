namespace AudioFileAdjuster;

// In place radix 2 FFT on separate real/imaginary arrays, with tables precomputed for one size (a power of 2)
public class Fft
{
    int size;
    int[] bitReversed;
    float[] cosTable;
    float[] sinTable;

    public Fft(int size)
    {
        this.size = size;
        bitReversed = new int[size];
        int bits = (int)Math.Log2(size);
        for (int i = 0; i < size; i++)
        {
            int reversed = 0;
            for (int bit = 0; bit < bits; bit++)
            {
                reversed |= ((i >> bit) & 1) << (bits - 1 - bit);
            }
            bitReversed[i] = reversed;
        }
        cosTable = new float[size / 2];
        sinTable = new float[size / 2];
        for (int i = 0; i < size / 2; i++)
        {
            cosTable[i] = (float)Math.Cos(-2 * Math.PI * i / size);
            sinTable[i] = (float)Math.Sin(-2 * Math.PI * i / size);
        }
    }

    public void Transform(float[] real, float[] imaginary)
    {
        for (int i = 0; i < size; i++)
        {
            int j = bitReversed[i];
            if (i >= j) continue;
            (real[i], real[j]) = (real[j], real[i]);
            (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
        }
        for (int length = 2; length <= size; length <<= 1)
        {
            int half = length / 2;
            int tableStep = size / length;
            for (int i = 0; i < size; i += length)
            {
                for (int j = 0; j < half; j++)
                {
                    float cos = cosTable[j * tableStep];
                    float sin = sinTable[j * tableStep];
                    int even = i + j;
                    int odd = even + half;
                    float oddReal = real[odd] * cos - imaginary[odd] * sin;
                    float oddImaginary = real[odd] * sin + imaginary[odd] * cos;
                    real[odd] = real[even] - oddReal;
                    imaginary[odd] = imaginary[even] - oddImaginary;
                    real[even] += oddReal;
                    imaginary[even] += oddImaginary;
                }
            }
        }
    }
}
