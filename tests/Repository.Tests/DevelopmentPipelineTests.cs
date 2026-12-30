using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Repository.Tests;

public sealed class DevelopmentPipelineTests
{
    [Theory]
    [InlineData("sh")]
    [InlineData("ps1")]
    public void CiRunsTheTestAndImportStepsOnceThroughExport(string extension)
    {
        string root = ArchitectureBoundariesTests.FindRepositoryRoot();

        // Match command positions in workflow run steps and direct shell invocations.
        string[] Steps(string file)
        {
            string source = File.ReadAllText(Path.Combine(root, file));
            const string command = @"(?m)^[ \t]*(?:run: |& )?[^#\s]+/";
            return Regex.Matches(source, command + $@"(validate|build|test|import|export|smoke)\.{extension}\b")
                .Select(match => match.Groups[1].Value)
                .ToArray();
        }

        Assert.Equal(["export", "smoke"], Steps(".github/workflows/ci.yml"));
        Assert.Equal(["test", "import"], Steps($"scripts/export.{extension}"));
        Assert.Equal(["build"], Steps($"scripts/test.{extension}"));
        Assert.Equal(["validate"], Steps($"scripts/build.{extension}"));
    }

    [Fact]
    public async Task NativeSmokeFailsWithoutRebuildingWhenExportIsMissing()
    {
        string root = ArchitectureBoundariesTests.FindRepositoryRoot();
        string extension = OperatingSystem.IsWindows() ? "ps1" : "sh";
        DirectoryInfo fixture = Directory.CreateTempSubdirectory("missing-export-");
        try
        {
            string scripts = fixture.CreateSubdirectory("scripts").FullName;
            string smoke = $"smoke.{extension}";
            File.Copy(Path.Combine(root, "scripts", smoke), Path.Combine(scripts, smoke));

            // A failed fallback export would also exit nonzero. Record any attempt to run it.
            string exporter = Path.Combine(scripts, $"export.{extension}");
            ProcessStartInfo start = new(OperatingSystem.IsWindows() ? "pwsh" : "bash")
            {
                WorkingDirectory = scripts,
                UseShellExecute = false,
                RedirectStandardError = true,
            };
            if (OperatingSystem.IsWindows())
            {
                File.WriteAllText(exporter, "Set-Content -Path export-called -Value 1\nexit 1\n");
                start.ArgumentList.Add("-NoProfile");
                start.ArgumentList.Add("-NonInteractive");
                start.ArgumentList.Add("-File");
            }
            else
            {
                File.WriteAllText(exporter, "#!/bin/sh\ntouch export-called\nexit 1\n");
                File.SetUnixFileMode(exporter, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }

            start.ArgumentList.Add(smoke);
            using Process process = Process.Start(start)!;
            string error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.NotEqual(0, process.ExitCode);
            Assert.False(File.Exists(Path.Combine(scripts, "export-called")));
            Assert.Contains("Missing", error, StringComparison.Ordinal);
        }
        finally
        {
            fixture.Delete(recursive: true);
        }
    }
}
