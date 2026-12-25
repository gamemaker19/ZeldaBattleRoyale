using Microsoft.Diagnostics.Tracing.Etlx;

namespace AllocDiagsessionAnalyzer;

static class CallStackFormatting
{
    const int MaxFrames = 25;

    // Walks a resolved call stack from leaf to root and formats it as a readable, indented frame
    // list an AI agent (or a human) can scan directly, e.g.:
    //   SomeMethod
    //     <- CallerMethod
    //     <- CallerOfCaller
    // Skips frames with no resolved method name (native OS/CLR/profiler infrastructure with no
    // loaded symbols, e.g. ntdll or the VS profiler's own hook) - they're noise for this purpose,
    // not useful call-site information.
    public static string Format(TraceLog traceLog, CallStackIndex callStackIndex)
    {
        List<string> frames = [];
        TraceCallStack? stack = traceLog.CallStacks[callStackIndex];
        while (stack != null && frames.Count < MaxFrames)
        {
            string methodName = stack.CodeAddress.FullMethodName;
            if (!string.IsNullOrEmpty(methodName))
            {
                frames.Add(methodName);
            }
            stack = stack.Caller;
        }

        return frames.Count == 0 ? "(no frames with resolved method names)" : string.Join("\n    <- ", frames);
    }
}
