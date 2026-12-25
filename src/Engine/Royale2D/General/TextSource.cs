using System.Text;

namespace Royale2D
{
    public readonly struct TextSource
    {
        public readonly string? text;
        public readonly StringBuilder? stringBuilder;

        public int Length =>
            text?.Length ??
            stringBuilder?.Length ??
            0;

        public char this[int index] =>
            text != null
                ? text[index]
                : stringBuilder![index];

        public TextSource(string text)
        {
            this.text = text;
            stringBuilder = null;
        }

        public TextSource(StringBuilder stringBuilder)
        {
            text = null;
            this.stringBuilder = stringBuilder;
        }

        public static implicit operator TextSource(string text) => new(text);
        public static implicit operator TextSource(StringBuilder stringBuilder) => new(stringBuilder);
    }
}
