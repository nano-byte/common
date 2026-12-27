// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Threading;

public class LatestBackgroundResultTest
{
    /// <summary>
    /// Waits for a condition instead of a fixed time, since background computations may start late if the thread pool is busy.
    /// </summary>
    private static void WaitUntil(Func<bool> condition)
        => SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(10)).Should().BeTrue(because: "the background computation should finish in time");

    [Fact]
    public async Task ResultNullBeforeRun()
    {
        var subject = new LatestBackgroundResult<string>();
        subject.Result.Should().BeNull();
        await Task.CompletedTask;
    }

    [Fact]
    public void ResultAvailableAfterRun()
    {
        var subject = new LatestBackgroundResult<string>();
        subject.Run(_ => "hello");

        WaitUntil(() => subject.Result != null);

        subject.Result.Should().Be("hello");
    }

    [Fact]
    public void ResultPersistsAfterReading()
    {
        var subject = new LatestBackgroundResult<string>();
        subject.Run(_ => "hello");

        WaitUntil(() => subject.Result != null);

        _ = subject.Result;
        subject.Result.Should().Be("hello");
    }

    [Fact]
    public void ConsumeResultClearsResult()
    {
        var subject = new LatestBackgroundResult<string>();
        subject.Run(_ => "hello");

        WaitUntil(() => subject.Result != null);

        subject.ConsumeResult().Should().Be("hello");
        subject.Result.Should().BeNull();
        subject.ConsumeResult().Should().BeNull();
    }

    [Fact]
    public async Task RunCancelsInProgressComputation()
    {
        var subject = new LatestBackgroundResult<string>();
        bool firstCanceled = false;

        var gate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously); // Do not continue test on the thread of the computation
        subject.Run(ct =>
        {
            gate.SetResult(null);
            try { Task.Delay(10_000, ct).Wait(ct); }
            catch (OperationCanceledException) { firstCanceled = true; }
            return "first";
        });

        await gate.Task.WaitAsync(TestContext.Current.CancellationToken);
        subject.Run(_ => "second");

        WaitUntil(() => firstCanceled && subject.Result != null);
        await Task.Delay(100, TestContext.Current.CancellationToken); // Give the canceled computation a chance to incorrectly set its result

        firstCanceled.Should().BeTrue();
        subject.Result.Should().Be("second");
    }

    [Fact]
    public void CancelClearsResult()
    {
        var subject = new LatestBackgroundResult<string>();
        subject.Run(_ => "hello");

        WaitUntil(() => subject.Result != null);

        subject.Cancel();

        subject.Result.Should().BeNull();
    }

    [Fact]
    public async Task CancelStopsInProgressComputation()
    {
        var subject = new LatestBackgroundResult<string>();
        bool canceled = false;

        var gate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously); // Do not continue test on the thread of the computation
        subject.Run(ct =>
        {
            gate.SetResult(null);
            try { Task.Delay(10_000, ct).Wait(ct); }
            catch (OperationCanceledException) { canceled = true; }
            return "value";
        });

        await gate.Task.WaitAsync(TestContext.Current.CancellationToken);
        subject.Cancel();

        WaitUntil(() => canceled);
        await Task.Delay(100, TestContext.Current.CancellationToken); // Give the canceled computation a chance to incorrectly set its result

        canceled.Should().BeTrue();
        subject.Result.Should().BeNull();
    }
}
