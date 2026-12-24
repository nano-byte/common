// Copyright Bastian Eicher
// Licensed under the MIT License

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using NanoByte.Common.Native;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Networking.WinSock;

#if NET
using System.Net.Http;
using NanoByte.Common.Native.DBus;
using Tmds.DBus.Protocol;
#endif

namespace NanoByte.Common.Net;

/// <summary>
/// Provides helper methods for the <see cref="System.Net"/> subsystem.
/// </summary>
public static class NetUtils
{
    /// <summary>
    /// Applies environment variable HTTP proxy server configuration if present.
    /// </summary>
    /// <remarks>Uses classic Linux environment variables: <c>http_proxy</c>, <c>http_proxy_user</c>, <c>http_proxy_pass</c>, <c>no_proxy</c></remarks>
    public static void ApplyProxy()
    {
#if NETFRAMEWORK
        try
        {
#endif
            if (GetProxyAddress() is {} address)
            {
                var proxy = new WebProxy(address) {BypassList = GetProxyBypassList()};
                if (GetProxyCredentials() is {} credentials)
                    proxy.Credentials = credentials;

                WebRequest.DefaultWebProxy = proxy;
#if NET
                HttpClient.DefaultProxy = proxy;
#endif
            }
            else
            {
                if (WebRequest.DefaultWebProxy is {} defaultWebProxy)
                    defaultWebProxy.Credentials ??= CredentialCache.DefaultCredentials;
#if NET
                HttpClient.DefaultProxy.Credentials ??= CredentialCache.DefaultCredentials;
#endif
            }
#if NETFRAMEWORK
        }
        #region Error handling
        catch (System.Configuration.ConfigurationErrorsException ex)
        {
            Log.Warn("Failed to apply proxy configuration due problems with .NET Framework machine configuration", ex);
        }
        #endregion
#endif
    }

    private static Uri? GetProxyAddress()
    {
        if (GetEnvVar("http_proxy") is not {} value) return null;
        if (!Uri.TryCreate(value.Contains("://") ? value : "http://" + value, UriKind.Absolute, out var address))
        {
            Log.Warn("Unable to parse http_proxy value as URI: " + value);
            return null;
        }
        return address;
    }

    private static NetworkCredential? GetProxyCredentials()
        => GetEnvVar("http_proxy_user") is {} username
        && GetEnvVar("http_proxy_pass") is {} password
            ? new(username, password)
            : null;

    /// <summary>
    /// Gets regular expressions for addresses of hosts listed in <c>no_proxy</c> and their subdomains.
    /// </summary>
    private static string[] GetProxyBypassList()
        => (GetEnvVar("no_proxy") ?? "")
          .Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)
          .Select(x => x == "*" ? "." : $@"^[a-z]+://([^/]+\.)?{Regex.Escape(x.TrimStart('*', '.'))}(:\d+)?$")
          .ToArray();

    private static string? GetEnvVar(string name)
        => (Environment.GetEnvironmentVariable(name)
         ?? Environment.GetEnvironmentVariable(name.ToUpperInvariant())).EmptyAsNull();

    /// <summary>
    /// Enables TLS 1.2 and TLS 1.3 support if available.
    /// </summary>
    public static void ConfigureTls()
    {
        try
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        }
        catch (NotSupportedException)
        {
            Log.Warn(Resources.Tls12SupportMissing);
        }

        try
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; // TLS 1.3
        }
        catch (NotSupportedException)
        {}
    }

    /// <summary>
    /// Makes the SSL validation subsystem trust a set of certificates, even if their certificate chain is not trusted.
    /// </summary>
    /// <param name="publicKeys">The public keys of the certificates to trust.</param>
    /// <remarks>This method affects the global state of the <see cref="AppDomain"/>. On .NET it only affects <see cref="DownloadFile"/>, <see cref="HttpRangeStream"/> and the legacy <see cref="WebRequest"/> API, but not other <see cref="System.Net.Http.HttpClient"/>s. Calling it more than once is not cumulative and will overwrite previous certificates. You should call this method exactly once near the beginning of your application.</remarks>
    public static void TrustCertificates(params string[] publicKeys)
    {
        #region Sanity checks
        if (publicKeys == null) throw new ArgumentNullException(nameof(publicKeys));
        #endregion

        _trustedPublicKeys = [..publicKeys];
        ServicePointManager.ServerCertificateValidationCallback = ValidateServerCertificate;
    }

    private static volatile string[] _trustedPublicKeys = [];

    /// <summary>
    /// Accepts valid certificates as well as certificates that have an untrusted chain but were passed to <see cref="TrustCertificates"/>.
    /// </summary>
    internal static bool ValidateServerCertificate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors sslPolicyErrors)
        => sslPolicyErrors == SslPolicyErrors.None
        || sslPolicyErrors == SslPolicyErrors.RemoteCertificateChainErrors && certificate != null && _trustedPublicKeys.Contains(certificate.GetPublicKeyString());

    /// <summary>
    /// Returns the current state of the internet connection.
    /// When unsure assumes a connection is available.
    /// </summary>
    public static Connectivity GetInternetConnectivity()
    {
        try
        {
            if (WindowsUtils.IsWindows102004 && PInvoke.GetNetworkConnectivityHint(out var connectivity) == WIN32_ERROR.NO_ERROR)
            {
                if (connectivity.ConnectivityLevel is NL_NETWORK_CONNECTIVITY_LEVEL_HINT.NetworkConnectivityLevelHintNone or NL_NETWORK_CONNECTIVITY_LEVEL_HINT.NetworkConnectivityLevelHintConstrainedInternetAccess)
                    return Connectivity.None;

                if (connectivity.ConnectivityCost is NL_NETWORK_CONNECTIVITY_COST_HINT.NetworkConnectivityCostHintFixed or NL_NETWORK_CONNECTIVITY_COST_HINT.NetworkConnectivityCostHintVariable
                 || connectivity.Roaming
                 || connectivity.OverDataLimit)
                    return Connectivity.Metered;

                return Connectivity.Normal;
            }

            if (WindowsUtils.IsWindowsNT)
#pragma warning disable CA1416 // CsWin32 annotates exact Windows builds
                return PInvoke.InternetGetConnectedState(out _) ? Connectivity.Normal : Connectivity.None;
#pragma warning restore CA1416

#if NET
            if (UnixUtils.IsLinux)
            {
                var networkManager = new NetworkManager(DBusConnection.System, "org.freedesktop.NetworkManager", "/org/freedesktop/NetworkManager");
                if (networkManager.GetConnectivityAsync().Result is NetworkManager.ConnectivityNone or NetworkManager.ConnectivityPortal)
                    return Connectivity.None;
                if (networkManager.GetMeteredAsync().Result is NetworkManager.MeteredYes or NetworkManager.MeteredGuessYes)
                    return Connectivity.Metered;
            }
#endif

            return NetworkInterface.GetIsNetworkAvailable() ? Connectivity.Normal : Connectivity.None;
        }
        #region Error handling
        catch (Exception ex)
        {
            Log.Debug("Problem detecting internet connectivity state", ex);
            return Connectivity.Normal;
        }
        #endregion
    }
}
