using TensorSharp.AgentHost.CodeExec;
using TensorSharp.AgentHost.Skills;

namespace InferenceWeb.Tests;

public sealed class PowerShellOutputFlushTests
{
    [WindowsPowerShellFact]
    public void SelectedFileObjectsAreFlushedAndNativeExitStatusIsPreserved()
    {
        string root = Path.Combine(Path.GetTempPath(), "ts-powershell-output-" + Guid.NewGuid().ToString("N"));
        var manager = new SessionWorkspaceManager(root);
        var workspace = manager.GetOrCreate("formatting");
        File.WriteAllText(Path.Combine(workspace.WorkDirectory, "alpha.md"), "markdown");
        File.WriteAllText(Path.Combine(workspace.WorkDirectory, "beta.md"), "markdown");
        File.WriteAllText(Path.Combine(workspace.WorkDirectory, "excluded.txt"), "not markdown");
        using var runner = new ShellRunner(new CodeExecOptions
        {
            Enabled = true,
            Unconfined = true,
            Sandbox = SkillSandboxMode.Off,
            Shell = "powershell.exe",
            ScratchDirectory = root,
            Timeout = TimeSpan.FromSeconds(15),
        });
        try
        {
            foreach (int exit in new[] { 0, 7 })
            {
                var result = runner.Run(new ShellRequest(
                    "Get-ChildItem -LiteralPath . -File -Filter '*.md' | Select-Object Name\n"
                    + "$global:LASTEXITCODE = " + exit), workspace);
                Assert.Equal(exit == 0, result.Ok);
                Assert.Contains("exit " + exit, result.Content);
                Assert.Contains("alpha.md", result.Content);
                Assert.Contains("beta.md", result.Content);
                Assert.DoesNotContain("excluded.txt", result.Content);
            }
        }
        finally
        {
            manager.Release("formatting");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}

public sealed class WindowsPowerShellFactAttribute : FactAttribute
{
    public WindowsPowerShellFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Requires Windows PowerShell for its delayed formatting pipeline.";
    }
}
