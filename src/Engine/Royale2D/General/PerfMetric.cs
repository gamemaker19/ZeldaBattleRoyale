using System.Numerics;
using System.Text;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Tracks and displays a performance metric over time for any arbitrary numeric type / resource (memory, allocs, etc).
    // Rendering is allocation-free so the charts don't pollute the Alloc chart or trigger the GCs they're measuring
    public class PerfMetric<T> where T : INumberBase<T>
    {
        // Number of samples kept and rendered in the sliding chart window.
        public int maxStoredValueCount = 150;
        // Number of recent samples used for the top-right value; one high outlier is trimmed from this window.
        public int displayAverageValueCount = 12;

        public List<T> values = [];

        public string label = "";
        public string valueSuffix = "ms";
        public string averageFormat = "0.0";
        public bool displayLatestValue;

        public int chartWidth = 180;
        public int chartHeight = 40;
        public int rollingAverageValueCount = 60;

        public float minValue = 0;
        public float? maxValue;
        public float? midValue;
        public float autoMidScaleChangePercent = 0.25f;
        public float autoMidScaleMinChange = 0.5f;
        float? autoMidScaleValue;

        public Color backgroundColor = new Color(64, 64, 64, 96);
        public Color outlineColor = new Color(160, 160, 160, 128);
        public Color plotColor = new Color(0, 255, 128, 220);
        public Color tickColor = new Color(160, 160, 160, 128);
        public Color textColor = new Color(255, 255, 255, 230);

        public int padding = 3;
        public int yAxisLabelWidth = 18;
        public float lineThickness = 1;
        public bool showPoints;
        public float pointRadius = 1;

        readonly StringBuilder displayTextSb = new();
        readonly StringBuilder tickTextSb = new();

        public PerfMetric() { }

        public void AddValue(T value)
        {
            values.Add(value);
            int maxKeptValues = Math.Max(maxStoredValueCount, chartWidth);
            if (values.Count > maxKeptValues)
            {
                values.RemoveRange(0, values.Count - maxKeptValues);
            }
        }

        public void Render(Drawer drawer, int offX, int offY)
        {
            Render(drawer, offX, offY, chartWidth, chartHeight);
        }

        public void Render(Drawer drawer, int offX, int offY, int width, int height)
        {
            drawer.DrawRectWH(offX, offY, width, height, true, backgroundColor, 1, outlineColor, ZIndex.UIGlobal);

            if (Debug.main?.hidePerfMetricGraphs != true)
            {
                RenderGraph(drawer, offX, offY, width, height);
            }

            if (values.Count == 0)
            {
                DrawDisplayValueText(drawer, offX, offY, width, 0);
                return;
            }
            DrawDisplayValueText(drawer, offX, offY, width, GetDisplayValue());
        }

        private void RenderGraph(Drawer drawer, int offX, int offY, int width, int height)
        {
            int visibleValueCount = values.Count;

            float yMin = 0;
            float visibleMax = GetVisibleMax();
            float autoMid = GetAutoMidScale(Math.Max(GetRollingAverage(), minValue + 0.5f));
            float yMax = maxValue ?? Math.Max(Math.Max(autoMid * 2, visibleMax), minValue + 1);
            if (yMax <= yMin) yMax = yMin + 1;
            float yMid = midValue ?? ((yMin + yMax) / 2);

            float plotX = offX + padding + yAxisLabelWidth;
            float plotY = offY + padding;
            float plotW = Math.Max(1, width - (padding * 2) - yAxisLabelWidth);
            float plotH = Math.Max(1, height - (padding * 2));

            DrawYAxisTick(drawer, offX, plotX, plotY, plotW, plotH, yMax, yMin, yMax, AlignY.Top);
            DrawYAxisTick(drawer, offX, plotX, plotY, plotW, plotH, yMid, yMin, yMax, AlignY.Middle);
            DrawYAxisTick(drawer, offX, plotX, plotY, plotW, plotH, 0, yMin, yMax, AlignY.Bottom);

            if (visibleValueCount == 0)
            {
                return;
            }

            Point? previousPoint = null;
            int bucketCount = Math.Min(visibleValueCount, Math.Max(1, (int)plotW));
            for (int i = 0; i < bucketCount; i++)
            {
                int bucketStart = (i * visibleValueCount) / bucketCount;
                int bucketEnd = ((i + 1) * visibleValueCount) / bucketCount;
                float clampedValue = Math.Clamp(GetBucketMax(bucketStart, bucketEnd), yMin, yMax);
                float x = plotX + (bucketCount == 1 ? 0 : (plotW * i) / (bucketCount - 1));
                float yPercent = (clampedValue - yMin) / (yMax - yMin);
                float y = plotY + plotH - (plotH * yPercent);
                var point = new Point(x, y);

                if (previousPoint != null)
                {
                    drawer.DrawLine(previousPoint.Value.x, previousPoint.Value.y, point.x, point.y, plotColor, lineThickness, ZIndex.UIGlobal);
                }

                if (showPoints)
                {
                    drawer.DrawCircle(point.x, point.y, pointRadius, true, plotColor, zIndex: ZIndex.UIGlobal);
                }

                previousPoint = point;
            }
        }

        private float GetVisibleMax()
        {
            float result = minValue;
            for (int i = 0; i < values.Count; i++)
            {
                result = Math.Max(result, ConvertValue(values[i]));
            }

            return result;
        }

        private float GetBucketMax(int start, int end)
        {
            float result = minValue;
            for (int i = start; i < end; i++)
            {
                result = Math.Max(result, ConvertValue(values[i]));
            }

            return result;
        }

        private float GetAutoMidScale(float targetMidScale)
        {
            if (autoMidScaleValue == null)
            {
                autoMidScaleValue = targetMidScale;
                return targetMidScale;
            }

            float currentMidScale = autoMidScaleValue.Value;
            float significantChange = Math.Max(autoMidScaleMinChange, currentMidScale * autoMidScaleChangePercent);
            if (Math.Abs(targetMidScale - currentMidScale) >= significantChange)
            {
                autoMidScaleValue = targetMidScale;
            }

            return autoMidScaleValue.Value;
        }

        private void DrawDisplayValueText(Drawer drawer, int offX, int offY, int width, float value)
        {
            drawer.DrawText(
                GetDisplayText(value),
                offX + width - padding,
                offY + padding,
                alignX: AlignX.Right,
                fontType: FontType.Small,
                zIndex: ZIndex.UIGlobal);
        }

        private float GetDisplayValue()
        {
            if (displayLatestValue)
            {
                return ConvertValue(values[^1]);
            }

            int count = Math.Min(values.Count, displayAverageValueCount);
            if (count == 0) return 0;

            float sum = 0;
            float highest = float.MinValue;
            for (int i = values.Count - count; i < values.Count; i++)
            {
                float value = ConvertValue(values[i]);
                sum += value;
                if (value > highest)
                {
                    highest = value;
                }
            }

            if (count >= 4)
            {
                sum -= highest;
                count--;
            }

            return sum / count;
        }

        private void DrawYAxisTick(Drawer drawer, int offX, float plotX, float plotY, float plotW, float plotH, float value, float yMin, float yMax, AlignY alignY)
        {
            float clampedValue = Math.Clamp(value, yMin, yMax);
            float yPercent = (clampedValue - yMin) / (yMax - yMin);
            float y = plotY + plotH - (plotH * yPercent);

            drawer.DrawLine(plotX, y, plotX + plotW, y, tickColor, 1, ZIndex.UIGlobal);
            drawer.DrawText(GetTickDisplayText(value), offX + padding, y, alignY: alignY, fontType: FontType.Small, zIndex: ZIndex.UIGlobal);
        }

        private float GetRollingAverage()
        {
            int count = Math.Min(values.Count, rollingAverageValueCount);
            if (count == 0) return 0;

            float sum = 0;
            for (int i = values.Count - count; i < values.Count; i++)
            {
                sum += ConvertValue(values[i]);
            }

            return sum / count;
        }

        private StringBuilder GetDisplayText(float rollingAverage)
        {
            displayTextSb.Clear();
            if (!string.IsNullOrEmpty(label)) displayTextSb.Append(label).Append(": ");
            return displayTextSb.AppendFormatted(rollingAverage, averageFormat).Append(valueSuffix);
        }

        private StringBuilder GetTickDisplayText(float value)
        {
            return tickTextSb.Clear().AppendFormatted(value, averageFormat).Append(valueSuffix);
        }

        // Generic math, since Convert.ToSingle(T) goes through the object overload and boxes every value
        private static float ConvertValue(T value)
        {
            return float.CreateTruncating(value);
        }
    }
}
