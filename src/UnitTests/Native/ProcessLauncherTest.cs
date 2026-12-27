// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Text;
using System.Threading.Tasks;

namespace NanoByte.Common.Native;

/// <summary>
/// Contains test methods for <see cref="ProcessLauncher"/>.
/// </summary>
public class ProcessLauncherTest
{
    [Fact]
    public void Run()
    {
        new ProcessLauncher(WindowsUtils.IsWindows ? "attrib" : "ls").Run();
    }

    [Fact]
    public void RunAndCapture()
    {
        string output = new ProcessLauncher(WindowsUtils.IsWindows ? "attrib" : "ls").RunAndCapture();
        output.Length.Should().BeGreaterThan(1);
    }

    /// <summary>
    /// Runs a process that reads stdin until the end. Fails instead of hanging if stdin is not closed.
    /// </summary>
    private static async Task<string> RunWithStdinDataAsync(ProcessLauncher launcher)
    {
        var data = new ArraySegment<byte>(Encoding.ASCII.GetBytes("-data-"), offset: 1, count: 4);
        var task = Task.Run(() => launcher.RunAndCapture(data), TestContext.Current.CancellationToken);

        (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)))
           .Should().BeSameAs(task, because: "the process should see the end of stdin");
        return (await task).Trim();
    }

    [Fact]
    public async Task RunAndCaptureClosesStdinAfterData()
        => (await RunWithStdinDataAsync(new ProcessLauncher("sort"))).Should().Be("data");

    /// <summary>
    /// Ensures <see cref="ProcessLauncher.OnStderr"/> overrides can still write to stdin after it was closed.
    /// </summary>
    [Fact]
    public async Task RunAndCaptureOnStderrWithClosedStdin()
    {
        var launcher = WindowsUtils.IsWindows
            ? new RespondingLauncher("cmd.exe", "/c \"sort& echo question 1>&2\"")
            : new RespondingLauncher("/bin/sh", "-c \"sort; echo question >&2\"");

        (await RunWithStdinDataAsync(launcher)).Should().Be("data");
        launcher.Lines.Should().Equal("question");
    }

    private class RespondingLauncher(string fileName, string arguments) : ProcessLauncher(fileName, arguments)
    {
        public readonly List<string> Lines = [];

        protected override void OnStderr(string line, StreamWriter stdin)
        {
            Lines.Add(line.Trim());
            stdin.WriteLine("answer");
            stdin.Flush();
        }
    }
}
