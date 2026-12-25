using Lidgren.Network;
using System.Diagnostics;

namespace Royale2D
{
    public partial class Debug
    {
        public bool showPerfMetrics;
        public bool hidePerfMetricGraphs;
        public bool measureAllocPerfAutomatically;

        // Perf metric collection/render toggles
        public bool updateTimePerfMetricEnabled;
        public bool botUpdateTimePerfMetricEnabled;
        public bool renderTimePerfMetricEnabled;
        public bool displayTimePerfMetricEnabled;
        public bool frameAllocationsPerfMetricEnabled;
        public bool processMemoryPerfMetricEnabled;
        public bool downloadBandwidthPerfMetricEnabled;
        public bool uploadBandwidthPerfMetricEnabled;
        public bool totalBytesSentPerfMetricEnabled;
        public bool totalBytesReceivedPerfMetricEnabled;

        public Stopwatch updatePerfStopwatch = new Stopwatch();
        public Stopwatch renderPerfStopwatch = new Stopwatch();
        public Stopwatch debugPerfStopwatch = new Stopwatch();
        public Stopwatch displayPerfStopwatch = new Stopwatch();
        public PerfMetric<long> updateTimePM = new PerfMetric<long>();
        public PerfMetric<float> botUpdateTimePM = new PerfMetric<float>();
        public PerfMetric<long> renderTimePM = new PerfMetric<long>();
        public PerfMetric<long> displayTimePM = new PerfMetric<long>();
        public PerfMetric<float> frameAllocationsPM = new PerfMetric<float>();
        public PerfMetric<float> processMemoryPM = new PerfMetric<float>();
        public BotLoadPerfMetrics botLoadPerfMetrics = new();
        public PerfMetric<float> downloadBandwidthPM = new PerfMetric<float>();
        public PerfMetric<float> uploadBandwidthPM = new PerfMetric<float>();
        public PerfMetric<float> totalBytesSentPM = new PerfMetric<float>();
        public PerfMetric<float> totalBytesReceivedPM = new PerfMetric<float>();
        public long botUpdatePerfTicksThisFrame;

        long frameStartAllocatedBytes;
        long frameAllocatedBytes;
        long ignoredAllocatedBytes;
        long ignoredRenderTime;
        NetPeer? networkPerfPeer;
        long previousNetworkStatsTicks;
        long previousNetworkStatsSentBytes;
        long previousNetworkStatsReceivedBytes;

        public bool debugProfileMode;

        public void EnableAllPerfMetrics()
        {
            downloadBandwidthPerfMetricEnabled = true;
            uploadBandwidthPerfMetricEnabled = true;
            totalBytesSentPerfMetricEnabled = true;
            totalBytesReceivedPerfMetricEnabled = true;
            measureAllocPerfAutomatically = true;
            updateTimePerfMetricEnabled = true;
            botUpdateTimePerfMetricEnabled = true;
            frameAllocationsPerfMetricEnabled = true;
            processMemoryPerfMetricEnabled = true;
            gcPausePerfMetricEnabled = true;
            EnableBotLoadPerfMetrics();
        }

        // Everything about how much bot work is running: bot update time plus the bot load column (see BotLoadPerfMetrics)
        public void EnableBotLoadPerfMetrics()
        {
            botUpdateTimePerfMetricEnabled = true;
            botLoadPerfMetrics.enabled = true;
        }

        public void StartUpdateMeasure()
        {
            if (!updateTimePerfMetricEnabled && !botUpdateTimePerfMetricEnabled)
            {
                return;
            }

            updatePerfStopwatch.Restart();
            botUpdatePerfTicksThisFrame = 0;
        }

        // Averaged over the steps run this rendered frame, so the charts show per-step cost at any frame rate
        public void EndUpdateMeasure(World? world, int stepCount)
        {
            botLoadPerfMetrics.Record(world);

            if (!updateTimePerfMetricEnabled && !botUpdateTimePerfMetricEnabled)
            {
                return;
            }

            updatePerfStopwatch.Stop();
            if (updateTimePerfMetricEnabled) updateTimePM.AddValue(updatePerfStopwatch.ElapsedMilliseconds / stepCount);
            if (botUpdateTimePerfMetricEnabled) botUpdateTimePM.AddValue(botUpdatePerfTicksThisFrame / stepCount / (float)TimeSpan.TicksPerMillisecond);
        }

        public long StartBotUpdateMeasure()
        {
            if (!botUpdateTimePerfMetricEnabled)
            {
                return 0;
            }

            return updatePerfStopwatch.Elapsed.Ticks;
        }

        public void EndBotUpdateMeasure(long updateStartTicks)
        {
            if (!botUpdateTimePerfMetricEnabled)
            {
                return;
            }

            botUpdatePerfTicksThisFrame += updatePerfStopwatch.Elapsed.Ticks - updateStartTicks;
        }

        public void StartRenderMeasure()
        {
            if (!renderTimePerfMetricEnabled)
            {
                return;
            }

            renderPerfStopwatch.Restart();
        }

        public void EndRenderMeasure()
        {
            if (!renderTimePerfMetricEnabled)
            {
                return;
            }

            renderPerfStopwatch.Stop();
            renderTimePM.AddValue(renderPerfStopwatch.ElapsedMilliseconds - ignoredRenderTime);
            ignoredRenderTime = 0;
        }

        public void StartDisplayMeasure()
        {
            if (!displayTimePerfMetricEnabled)
            {
                return;
            }

            displayPerfStopwatch.Restart();
        }

        public void EndDisplayMeasure()
        {
            if (!displayTimePerfMetricEnabled)
            {
                return;
            }

            displayPerfStopwatch.Stop();
            displayTimePM.AddValue(displayPerfStopwatch.ElapsedMilliseconds);
        }

        public void StartDebugRenderMeasure(out long debugBeforeAllocBytes)
        {
            if (!renderTimePerfMetricEnabled && !frameAllocationsPerfMetricEnabled)
            {
                debugBeforeAllocBytes = 0;
                return;
            }

            if (renderTimePerfMetricEnabled)
            {
                debugPerfStopwatch.Restart();
            }

            debugBeforeAllocBytes = frameAllocationsPerfMetricEnabled ? GC.GetAllocatedBytesForCurrentThread() : 0;
        }

        public void EndDebugRenderMeasure(long debugBeforeAllocBytes)
        {
            if (!renderTimePerfMetricEnabled && !frameAllocationsPerfMetricEnabled)
            {
                return;
            }

            if (frameAllocationsPerfMetricEnabled)
            {
                ignoredAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - debugBeforeAllocBytes;
            }

            if (renderTimePerfMetricEnabled)
            {
                debugPerfStopwatch.Stop();
                ignoredRenderTime = debugPerfStopwatch.ElapsedMilliseconds;
            }
        }

        public void AddFrameMemoryMetrics()
        {
            if (frameAllocationsPerfMetricEnabled) frameAllocationsPM.AddValue(frameAllocatedBytes);

            // Environment.WorkingSet, not Process.Refresh() + WorkingSet64, which re-queries full process info and allocates every call
            if (processMemoryPerfMetricEnabled) processMemoryPM.AddValue(Environment.WorkingSet / (1024f * 1024f));

            AddOnlineNetworkMetrics(Match.current as OnlineMatch);
        }

        public void StartAllocMeasure()
        {
            if (!frameAllocationsPerfMetricEnabled)
            {
                return;
            }

            ignoredAllocatedBytes = 0;
            frameStartAllocatedBytes = GC.GetAllocatedBytesForCurrentThread();
        }
        public void EndAllocMeasure()
        {
            if (!frameAllocationsPerfMetricEnabled)
            {
                return;
            }

            frameAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - frameStartAllocatedBytes - ignoredAllocatedBytes;
            ignoredAllocatedBytes = 0;
        }

        void TogglePerfMetrics(bool hideGraphs)
        {
            hidePerfMetricGraphs = hideGraphs;
            showPerfMetrics = !showPerfMetrics;
        }

        void RenderPerfCharts(Drawer drawer)
        {
            if (showPerfMetrics)
            {
                bool renderOnlineNetworkMetrics = Match.current is OnlineMatch;

                updateTimePM.label = "Update";
                botUpdateTimePM.label = "Bot Update";
                renderTimePM.label = "Render";
                displayTimePM.label = "Display";
                frameAllocationsPM.label = "Alloc";
                frameAllocationsPM.valueSuffix = "B";
                frameAllocationsPM.averageFormat = "0";
                processMemoryPM.label = "Memory";
                processMemoryPM.valueSuffix = "MB";
                processMemoryPM.averageFormat = "0";
                gcPausePM.label = "GC";
                downloadBandwidthPM.label = "Down";
                downloadBandwidthPM.valueSuffix = "KB/S";
                downloadBandwidthPM.averageFormat = "0.0";
                uploadBandwidthPM.label = "Up";
                uploadBandwidthPM.valueSuffix = "KB/S";
                uploadBandwidthPM.averageFormat = "0.0";
                totalBytesSentPM.label = "Sent";
                totalBytesSentPM.valueSuffix = "MB";
                totalBytesSentPM.averageFormat = "0.00";
                totalBytesSentPM.displayLatestValue = true;
                totalBytesReceivedPM.label = "Recv";
                totalBytesReceivedPM.valueSuffix = "MB";
                totalBytesReceivedPM.averageFormat = "0.00";
                totalBytesReceivedPM.displayLatestValue = true;

                int networkChartCount = 0;
                if (renderOnlineNetworkMetrics)
                {
                    if (downloadBandwidthPerfMetricEnabled) networkChartCount++;
                    if (uploadBandwidthPerfMetricEnabled) networkChartCount++;
                    if (totalBytesSentPerfMetricEnabled) networkChartCount++;
                    if (totalBytesReceivedPerfMetricEnabled) networkChartCount++;
                }
                int rightChartCount = botLoadPerfMetrics.chartCount + networkChartCount;

                const int chartX = 4;
                // Two narrower columns when there's a right one, since the screen is only 256 wide
                int chartW = rightChartCount > 0 ? 124 : 180;
                const int chartH = 32;
                const int chartGap = 3;
                int chartCount = 0;
                if (updateTimePerfMetricEnabled) chartCount++;
                if (botUpdateTimePerfMetricEnabled) chartCount++;
                if (renderTimePerfMetricEnabled) chartCount++;
                if (displayTimePerfMetricEnabled) chartCount++;
                if (frameAllocationsPerfMetricEnabled) chartCount++;
                if (processMemoryPerfMetricEnabled) chartCount++;
                if (gcPausePerfMetricEnabled) chartCount++;

                int chartY = Game.ScreenH - ((chartH + chartGap) * chartCount);

                if (updateTimePerfMetricEnabled)
                {
                    updateTimePM.Render(drawer, chartX, chartY, chartW, chartH);
                    chartY += chartH + chartGap;
                }
                if (botUpdateTimePerfMetricEnabled)
                {
                    botUpdateTimePM.Render(drawer, chartX, chartY, chartW, chartH);
                    chartY += chartH + chartGap;
                }
                if (renderTimePerfMetricEnabled)
                {
                    renderTimePM.Render(drawer, chartX, chartY, chartW, chartH);
                    chartY += chartH + chartGap;
                }
                if (displayTimePerfMetricEnabled)
                {
                    displayTimePM.Render(drawer, chartX, chartY, chartW, chartH);
                    chartY += chartH + chartGap;
                }
                if (frameAllocationsPerfMetricEnabled)
                {
                    frameAllocationsPM.Render(drawer, chartX, chartY, chartW, chartH);
                    chartY += chartH + chartGap;
                }
                if (processMemoryPerfMetricEnabled)
                {
                    processMemoryPM.Render(drawer, chartX, chartY, chartW, chartH);
                    chartY += chartH + chartGap;
                }
                if (gcPausePerfMetricEnabled)
                {
                    gcPausePM.Render(drawer, chartX, chartY, chartW, chartH);
                }

                if (rightChartCount == 0) return;

                // Bot load charts, then network ones, shrunk to fit the screen height if there are too many
                int rightChartX = Game.ScreenW - chartW - 4;
                int rightChartH = Math.Min(chartH, (Game.ScreenH / rightChartCount) - chartGap);
                int rightChartY = Game.ScreenH - ((rightChartH + chartGap) * rightChartCount);
                rightChartY = botLoadPerfMetrics.Render(drawer, rightChartX, rightChartY, chartW, rightChartH, chartGap);

                if (renderOnlineNetworkMetrics)
                {
                    if (downloadBandwidthPerfMetricEnabled)
                    {
                        downloadBandwidthPM.Render(drawer, rightChartX, rightChartY, chartW, rightChartH);
                        rightChartY += rightChartH + chartGap;
                    }
                    if (uploadBandwidthPerfMetricEnabled)
                    {
                        uploadBandwidthPM.Render(drawer, rightChartX, rightChartY, chartW, rightChartH);
                        rightChartY += rightChartH + chartGap;
                    }
                    if (totalBytesSentPerfMetricEnabled)
                    {
                        totalBytesSentPM.Render(drawer, rightChartX, rightChartY, chartW, rightChartH);
                        rightChartY += rightChartH + chartGap;
                    }
                    if (totalBytesReceivedPerfMetricEnabled)
                    {
                        totalBytesReceivedPM.Render(drawer, rightChartX, rightChartY, chartW, rightChartH);
                    }
                }
            }
        }

        void AddOnlineNetworkMetrics(OnlineMatch? onlineMatch)
        {
            if (!downloadBandwidthPerfMetricEnabled
                && !uploadBandwidthPerfMetricEnabled
                && !totalBytesSentPerfMetricEnabled
                && !totalBytesReceivedPerfMetricEnabled)
            {
                return;
            }

            NetPeer? peer = onlineMatch?.matchUdpClient.client;
            if (peer == null)
            {
                networkPerfPeer = null;
                previousNetworkStatsTicks = 0;
                previousNetworkStatsSentBytes = 0;
                previousNetworkStatsReceivedBytes = 0;
                return;
            }

            (long currentSentBytes, long currentReceivedBytes) = onlineMatch!.GetTotalNetBytes();
            long currentTicks = Stopwatch.GetTimestamp();

            if (networkPerfPeer != peer
                || previousNetworkStatsTicks == 0
                || currentSentBytes < previousNetworkStatsSentBytes
                || currentReceivedBytes < previousNetworkStatsReceivedBytes)
            {
                networkPerfPeer = peer;
                previousNetworkStatsTicks = currentTicks;
                previousNetworkStatsSentBytes = currentSentBytes;
                previousNetworkStatsReceivedBytes = currentReceivedBytes;

                if (downloadBandwidthPerfMetricEnabled) downloadBandwidthPM.AddValue(0);
                if (uploadBandwidthPerfMetricEnabled) uploadBandwidthPM.AddValue(0);
                if (totalBytesSentPerfMetricEnabled) totalBytesSentPM.AddValue(BytesToMb(currentSentBytes));
                if (totalBytesReceivedPerfMetricEnabled) totalBytesReceivedPM.AddValue(BytesToMb(currentReceivedBytes));
                return;
            }

            long elapsedTicks = currentTicks - previousNetworkStatsTicks;
            if (elapsedTicks <= 0)
            {
                return;
            }

            float elapsedSeconds = elapsedTicks / (float)Stopwatch.Frequency;
            if (downloadBandwidthPerfMetricEnabled) downloadBandwidthPM.AddValue(BytesToKb(currentReceivedBytes - previousNetworkStatsReceivedBytes) / elapsedSeconds);
            if (uploadBandwidthPerfMetricEnabled) uploadBandwidthPM.AddValue(BytesToKb(currentSentBytes - previousNetworkStatsSentBytes) / elapsedSeconds);
            if (totalBytesSentPerfMetricEnabled) totalBytesSentPM.AddValue(BytesToMb(currentSentBytes));
            if (totalBytesReceivedPerfMetricEnabled) totalBytesReceivedPM.AddValue(BytesToMb(currentReceivedBytes));

            previousNetworkStatsTicks = currentTicks;
            previousNetworkStatsSentBytes = currentSentBytes;
            previousNetworkStatsReceivedBytes = currentReceivedBytes;
        }

        static float BytesToMb(long bytes)
        {
            return bytes / (1024f * 1024f);
        }

        static float BytesToKb(long bytes)
        {
            return bytes / 1024f;
        }
    }
}
