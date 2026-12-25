// Decodes a Visual Studio CPU Usage .diagsession capture into a plain-text hot-path report that's readable directly by a human or
// an AI agent, instead of needing to open it in VS's own GUI-only profiler viewer. See AnalyzerRunner for the command line.
// Reports the game process's CPU samples (see CpuSampleReport.cs) by thread role, over time, by method and as a call tree, for all
// samples, the steady state after loading, and the steady state's main thread alone (the one that limits the frame rate).
// Writes <input-name>.cpu.txt next to the input. For allocation captures, use AllocDiagsessionAnalyzer instead
using CpuDiagsessionAnalyzer;
using DiagsessionCommon;

return AnalyzerRunner.Run(args, "CpuDiagsessionAnalyzer", "cpu", CpuSampleReport.Build);
