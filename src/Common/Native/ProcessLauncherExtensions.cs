// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Diagnostics;

namespace NanoByte.Common.Native;

/// <summary>
/// Extension methods for <see cref="IProcessLauncher"/>.
/// </summary>
public static class ProcessLauncherExtensions
{
    /// <param name="processLauncher">The sub process.</param>
    extension(IProcessLauncher processLauncher)
    {
        /// <summary>
        /// Runs the sub process, captures its stdout and stderr output and waits for it to exit.
        /// </summary>
        /// <param name="arguments">Command-line arguments to launch the process with.</param>
        /// <returns>The process' complete stdout output.</returns>
        /// <exception cref="IOException">There was a problem launching the executable.</exception>
        /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
        /// <exception cref="NotAdminException">The target process requires elevation.</exception>
        /// <exception cref="ExitCodeException">The process exited with a non-zero <see cref="Process.ExitCode"/>.</exception>
        public string RunAndCapture(params string[] arguments)
            => processLauncher.RunAndCapture(null, arguments);

        /// <summary>
        /// Runs the sub process, captures its stdout and stderr output and waits for it to exit.
        /// </summary>
        /// <param name="stdinData">Data to write to the process' stdin right after startup. Stdin is closed afterwards.</param>
        /// <param name="arguments">Command-line arguments to launch the process with.</param>
        /// <returns>The process' complete stdout output.</returns>
        /// <exception cref="IOException">There was a problem launching the executable.</exception>
        /// <exception cref="FileNotFoundException">The executable file could not be found.</exception>
        /// <exception cref="NotAdminException">The target process requires elevation.</exception>
        /// <exception cref="ExitCodeException">The process exited with a non-zero <see cref="Process.ExitCode"/>.</exception>
        public string RunAndCapture(ArraySegment<byte> stdinData, params string[] arguments)
            => processLauncher.RunAndCapture(writer =>
            {
                writer.BaseStream.Write(stdinData.Array!, stdinData.Offset, stdinData.Count);
                writer.BaseStream.Flush();
                writer.Close(); // Let the process see the end of stdin
            }, arguments);
    }
}
