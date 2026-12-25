using Microsoft.Diagnostics.Tracing.Etlx;

namespace DiagsessionCommon;

public static class StackFrames
{
    // Walks from the stack's innermost frame outward, then reverses so the result reads root-to-leaf (outermost caller first) for
    // building the call tree top-down. Unsymbolicated native frames (OS/CLR/driver code with no PDB loaded) are skipped, or with
    // includeUnresolvedModules kept as "[module]" (consecutive ones merged), which is where i.e. GPU driver and GC time shows up in CPU samples
    public static List<string> GetResolvedFramesRootToLeaf(TraceLog traceLog, CallStackIndex callStackIndex, bool includeUnresolvedModules = false)
    {
        List<string> leafToRoot = [];
        TraceCallStack? stack = traceLog.CallStacks[callStackIndex];
        while (stack != null)
        {
            string methodName = stack.CodeAddress.FullMethodName;
            if (!string.IsNullOrEmpty(methodName))
            {
                leafToRoot.Add(ShortenParameters(methodName));
            }
            else if (includeUnresolvedModules)
            {
                string moduleName = $"[{(string.IsNullOrEmpty(stack.CodeAddress.ModuleName) ? "unknown module" : stack.CodeAddress.ModuleName)}]";
                if (leafToRoot.Count == 0 || leafToRoot[^1] != moduleName)
                {
                    leafToRoot.Add(moduleName);
                }
            }
            stack = stack.Caller;
        }

        leafToRoot.Reverse();
        return leafToRoot;
    }

    // Native modules every thread's stack passes through (thread start, the .NET host, the runtime's managed entry), which only add noise to
    // rankings. The game's own apphost (its exe) is a plumbing frame too, not game code
    static readonly HashSet<string> PlumbingModuleFrames = ["[ntdll]", "[kernel32]", "[kernelbase]", "[hostfxr]", "[hostpolicy]", $"[{Shared.Versions.ExeName.ToLowerInvariant()}]", "[coreclr]", "[system.private.corelib]"];

    public static bool IsFrameworkFrame(string frame)
    {
        return frame.StartsWith("System.") || frame.StartsWith("Microsoft.") || frame.StartsWith("dynamicClass") || frame.StartsWith("Interop.") || IsPlumbingModuleFrame(frame);
    }

    public static bool IsPlumbingModuleFrame(string frame) => PlumbingModuleFrames.Contains(frame);

    // Full parameter signatures (i.e. "(value class System.ReadOnlySpan`1<unsigned int8>,class System.Text.Json...)") made up
    // most of the report's size, so they're replaced with "(...)". Overloads merge, but the type and method name are what matter
    static string ShortenParameters(string methodName)
    {
        int paramStart = methodName.IndexOf('(');
        if (paramStart < 0 || methodName.EndsWith("()")) return methodName;
        return string.Concat(methodName.AsSpan(0, paramStart), "(...)");
    }
}
