using System.Diagnostics;

namespace InferenceWeb.Tests;

public sealed class CpuAttentionStackTests
{
    [Theory]
    [InlineData("f16-serial", 64, 1)]
    [InlineData("f16-parallel", 1024, 2)]
    [InlineData("f16-serial", 32768, 1)]
    [InlineData("f16-parallel", 32768, 2)]
    [InlineData("f16-serial", 65536, 1)]
    [InlineData("f16-parallel", 65536, 2)]
    [InlineData("f32-serial", 64, 1)]
    [InlineData("f32-serial", 65536, 1)]
    [InlineData("f32-parallel", 65536, 2)]
    // More processors than KV heads forces the F32 split-K partial/merge path.
    [InlineData("f32-parallel", 131072, 8)]
    public async Task DecodeFitsWorkerSizedStackAndMatchesReference(string mode, int length, int processors)
    {
        DirectoryInfo root = new(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "TensorSharp.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        string probe = Path.Combine(root.FullName, "eng", "validation", "CpuAttentionStackProbe", "bin",
            configuration, "net10.0", "CpuAttentionStackProbe.dll");
        Assert.True(File.Exists(probe), "Build the test project so its attention probe project reference is built.");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(probe);
        start.ArgumentList.Add(mode);
        start.ArgumentList.Add(length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.Environment["DOTNET_PROCESSOR_COUNT"] = processors.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment["TS_CPU_THREADS"] = "2";
        start.Environment["TS_CPU_POOL"] = "1";
        using var child = Process.Start(start);
        Assert.NotNull(child);
        Task<string> stdout = child.StandardOutput.ReadToEndAsync();
        Task<string> stderr = child.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await child.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            child.Kill(entireProcessTree: true);
            throw new TimeoutException("Attention stack probe timed out.");
        }
        string output = await stdout + await stderr;
        Assert.True(child.ExitCode == 0, $"Attention probe exited {child.ExitCode}: {output}");
        Assert.Contains($"PASS {mode} length={length}", output);
    }
}
