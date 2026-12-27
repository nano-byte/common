// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using NanoByte.Common.Threading;

namespace NanoByte.Common.Tasks;

/// <summary>
/// Contains test methods for <see cref="ActionTask"/>.
/// </summary>
public class ActionTaskTest
{
    [Fact]
    public void TestCallback()
    {
        bool called = false;

        var task = new ActionTask("Test task", () => called = true);
        task.Run(TestContext.Current.CancellationToken);

        called.Should().BeTrue();
    }

    [Fact]
    public void TestExceptionPassing()
    {
        new ActionTask("Test task", () => throw new IOException("Test exception"))
           .Invoking(x => x.Run(TestContext.Current.CancellationToken)).Should().Throw<IOException>();
        new ActionTask("Test task", () => throw new WebException("Test exception"))
           .Invoking(x => x.Run(TestContext.Current.CancellationToken)).Should().Throw<WebException>();
    }

    [Theory]
    [InlineData(typeof(IOException), TaskState.IOError)]
    [InlineData(typeof(UnauthorizedAccessException), TaskState.IOError)]
    [InlineData(typeof(WebException), TaskState.WebError)]
    [InlineData(typeof(OperationCanceledException), TaskState.Canceled)]
    [InlineData(typeof(InvalidDataException), TaskState.IOError)]
    [InlineData(typeof(TimeoutException), TaskState.IOError)]
    public void TestFinalStateOnException(Type exceptionType, TaskState expectedState)
    {
        var states = new List<TaskState>();

        var task = new ActionTask("Test task", () => throw (Exception)Activator.CreateInstance(exceptionType)!);
        Assert.Throws(exceptionType, () => task.Run(TestContext.Current.CancellationToken, progress: new SynchronousProgress<TaskSnapshot>(x => states.Add(x.State))));

        states.Should().Equal(TaskState.Started, expectedState);
    }

    [Fact]
    public void TestFinalStateOnUnnoticedCancellation()
    {
        using var cts = new CancellationTokenSource();
        var states = new List<TaskState>();

        new ActionTask("Test task", cts.Cancel)
           .Invoking(x => x.Run(cts.Token, progress: new SynchronousProgress<TaskSnapshot>(snapshot => states.Add(snapshot.State))))
           .Should().Throw<OperationCanceledException>();

        states.Should().Equal(TaskState.Started, TaskState.Canceled);
    }
}
