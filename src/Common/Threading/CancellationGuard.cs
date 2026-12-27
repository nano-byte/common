// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Threading.Tasks;

namespace NanoByte.Common.Threading;

/// <summary>
/// Ensures that a block of code running on a background thread cleanly exits before a <see cref="CancellationTokenSource.Cancel()"/> call completes.
/// </summary>
/// <remarks>Do not use this if <see cref="CancellationTokenSource.Cancel()"/> is called from the same <see cref="SynchronizationContext"/> the guarded code is running under. This could lead to deadlocks.</remarks>
/// <example>
/// This class is best used in a using-block:
/// <code>
/// using (new CancellationGuard(cancellationToken))
/// {
///     // Your code
/// }
/// </code>
/// </example>
[SuppressMessage("Microsoft.Design", "CA1063:ImplementIDisposableCorrectly", Justification = "IDisposable is only implemented here to support using() blocks.")]
[MustDisposeResource]
public sealed class CancellationGuard : IDisposable
{
    private readonly CancellationTokenRegistration _registration;

    private readonly TaskCompletionSource<bool> _tcs = new();

    /// <summary>
    /// Registers a callback for the <paramref name="cancellationToken"/> that blocks calls to <see cref="CancellationTokenSource.Cancel()"/> until <see cref="Dispose"/> has been called.
    /// </summary>
    /// <param name="cancellationToken">Used to signal cancellation requests.</param>
    /// <remarks>Does not block if the <paramref name="cancellationToken"/> has already been cancelled. The guarded code should check for this itself.</remarks>
    public CancellationGuard(CancellationToken cancellationToken)
        : this(cancellationToken, Timeout.InfiniteTimeSpan)
    {}

    /// <summary>
    /// Registers a callback for the <paramref name="cancellationToken"/> that blocks calls to <see cref="CancellationTokenSource.Cancel()"/> until <see cref="Dispose"/> has been called.
    /// </summary>
    /// <param name="cancellationToken">Used to signal cancellation requests.</param>
    /// <param name="timeout">A timespan after which the cancellation will be considered completed even if <see cref="Dispose"/> has not been called yet.</param>
    /// <remarks>Does not block if the <paramref name="cancellationToken"/> has already been cancelled. The guarded code should check for this itself.</remarks>
    public CancellationGuard(CancellationToken cancellationToken, TimeSpan timeout)
    {
        int constructorThread = Environment.CurrentManagedThreadId;
        bool constructing = true;

        _registration = cancellationToken.Register(() =>
        {
            // Register() runs the callback synchronously if the token was already cancelled
            if (constructing && Environment.CurrentManagedThreadId == constructorThread) return;

            _tcs.Task.Wait(timeout);
        });

        constructing = false;
    }

    /// <summary>
    /// Releases the block and allows <see cref="CancellationTokenSource.Cancel()"/> to complete.
    /// </summary>
    [SuppressMessage("Microsoft.Design", "CA1063:ImplementIDisposableCorrectly", Justification = "IDisposable is only implemented here to support using() blocks.")]
    [SuppressMessage("Microsoft.Usage", "CA1816:CallGCSuppressFinalizeCorrectly", Justification = "IDisposable is only implemented here to support using() blocks.")]
    public void Dispose()
    {
        _tcs.SetResult(true);
        _registration.Dispose();
    }
}
