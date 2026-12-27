// Copyright Bastian Eicher
// Licensed under the MIT License

using NanoByte.Common.Tasks;

namespace NanoByte.Common.Threading;

/// <summary>
/// Contains test methods for <see cref="WaitTask"/>.
/// </summary>
public class WaitTaskTest
{
    [Fact]
    public async Task TestWait()
    {
        using var waitHandle = new ManualResetEvent(false);
        var task = new WaitTask("Test task", waitHandle);
        var waitTask = Task.Run(() => task.Run(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        waitHandle.Set();
        await waitTask;
        task.State.Should().Be(TaskState.Complete);
    }

    [Fact]
    public async Task TestCancel()
    {
        using var waitHandle = new ManualResetEvent(false);
        var task = new WaitTask("Test task", waitHandle);
        bool exceptionThrown = false;
        using var cancellationTokenSource = new CancellationTokenSource();
        var waitTask = Task.Run(() =>
        {
            try
            {
                task.Run(cancellationTokenSource.Token);
            }
            catch (OperationCanceledException)
            {
                exceptionThrown = true;
            }
        }, TestContext.Current.CancellationToken);

        // Start and then cancel the task
        Thread.Sleep(100);
        cancellationTokenSource.Cancel();
        await waitTask;

        exceptionThrown.Should().BeTrue(because: task.State.ToString());
    }

    [Fact]
    public void TestTimeout()
    {
        using var waitHandle = new ManualResetEvent(false);
        new WaitTask("Test task", waitHandle, millisecondsTimeout: 50)
           .Invoking(x => x.Run(TestContext.Current.CancellationToken))
           .Should().Throw<TimeoutException>();
    }

    [Fact]
    public void TestTimeoutNoHandle()
        => new WaitTask("Test task", millisecondsTimeout: 50)
          .Invoking(x => x.Run(TestContext.Current.CancellationToken))
          .Should().Throw<TimeoutException>();

    [Fact]
    public async Task TestCancelNoHandle()
    {
        var task = new WaitTask("Test task");
        using var cancellationTokenSource = new CancellationTokenSource();
        var waitTask = Task.Run(() => task.Run(cancellationTokenSource.Token), TestContext.Current.CancellationToken);

        // Start and then cancel the task
        Thread.Sleep(100);
        cancellationTokenSource.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => waitTask);
    }
}
