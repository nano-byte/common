// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Threading;

/// <summary>
/// Provides extension methods for <see cref="Application"/>.
/// </summary>
internal static class ApplicationExtensions
{
    /// <summary>
    /// Executes an action on the UI thread, waiting for it to complete. Rethrows any exceptions on the calling thread.
    /// </summary>
    /// <param name="application">The application whose UI thread to use.</param>
    /// <param name="action">The action to execute.</param>
    public static void InvokeRethrow(this Application application, [InstantHandle] Action action)
        => application.InvokeRethrow<object?>(() =>
        {
            action();
            return null;
        });

    /// <summary>
    /// Executes a function on the UI thread, waiting for it to complete. Rethrows any exceptions on the calling thread.
    /// </summary>
    /// <typeparam name="T">The type of the result returned by <paramref name="func"/>.</typeparam>
    /// <param name="application">The application whose UI thread to use.</param>
    /// <param name="func">The function to execute.</param>
    /// <returns>The result returned by <paramref name="func"/>.</returns>
    [SuppressMessage("Microsoft.Design", "CA1031:DoNotCatchGeneralExceptionTypes", Justification = "Exceptions are rethrown on the calling thread.")]
    public static T InvokeRethrow<T>(this Application application, [InstantHandle] Func<T> func)
    {
        T result = default!;
        Exception? exception = null;
        application.Invoke(() =>
        {
            try
            {
                result = func();
            }
            catch (Exception ex)
            {
                exception = ex; // Would terminate the process on some platforms (e.g., Gtk)
            }
        });
        exception?.Rethrow();
        return result;
    }
}
