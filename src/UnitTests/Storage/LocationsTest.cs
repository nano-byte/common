// Copyright Bastian Eicher
// Licensed under the MIT License

namespace NanoByte.Common.Storage;

[Collection(nameof(Locations))]
public class LocationsTest
{
    [Fact]
    public void InstallBaseDoesNotEndWithSlash()
    {
        Locations.InstallBase.Should().NotEndWith(Path.DirectorySeparatorChar.ToString());
    }

    [Fact]
    public void GetSaveConfigPathInPortableMode()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        using (Locations.Redirect(tempDir))
        {
            string path = Locations.GetSaveConfigPath("test-app", isFile: true, "subdir", "test.conf");
            path.Should().Be(Path.Combine(tempDir, "config", "subdir", "test.conf"));
            Directory.Exists(Path.Combine(tempDir, "config", "subdir")).Should().BeTrue();
        }
    }

    [Fact]
    public void GetSaveDataPathInPortableMode()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        using (Locations.Redirect(tempDir))
        {
            string path = Locations.GetSaveDataPath("test-app", isFile: false, "subdir", "test-data");
            path.Should().Be(Path.Combine(tempDir, "data", "subdir", "test-data"));
            Directory.Exists(path).Should().BeTrue();
        }
    }

    [Fact]
    public void GetLoadConfigPathsInPortableMode()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        string configDir = Path.Combine(tempDir, "config", "subdir");
        Directory.CreateDirectory(configDir);
        string configFile = Path.Combine(configDir, "test.conf");
        File.WriteAllText(configFile, "test");

        using (Locations.Redirect(tempDir))
        {
            var paths = Locations.GetLoadConfigPaths("test-app", isFile: true, "subdir", "test.conf");
            paths.Should().Contain(configFile);
        }
    }

    [Fact]
    public void GetLoadDataPathsInPortableMode()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        string dataDir = Path.Combine(tempDir, "data", "subdir");
        Directory.CreateDirectory(dataDir);
        string dataFile = Path.Combine(dataDir, "test-data");
        File.WriteAllText(dataFile, "test");

        using (Locations.Redirect(tempDir))
        {
            var paths = Locations.GetLoadDataPaths("test-app", isFile: true, "subdir", "test-data");
            paths.Should().Contain(dataFile);
        }
    }

    [Fact]
    public void GetCacheDirPathInPortableMode()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        using (Locations.Redirect(tempDir))
        {
            string path = Locations.GetCacheDirPath("test-app", machineWide: false, "subdir");
            path.Should().Be(Path.Combine(tempDir, "cache", "subdir"));
            Directory.Exists(path).Should().BeTrue();
        }
    }

    [Fact]
    public void GetCacheDirPathNormalMode()
    {
        string path = Locations.GetCacheDirPath("test-app", machineWide: false, "subdir");
        path.Should().Be(Path.GetFullPath(Path.Combine(Locations.UserCacheDir, "test-app", "subdir")));
        Directory.Exists(path).Should().BeTrue();
    }

    [Fact]
    public void GetInstalledFilePath()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        string testFile = Path.Combine(tempDir, "test-file");
        File.WriteAllText(testFile, "test");

        string originalInstallBase = Locations.InstallBase;
        try
        {
            Locations.OverrideInstallBase(tempDir);
            Locations.GetInstalledFilePath("test-file").Should().Be(testFile);
        }
        finally
        {
            Locations.OverrideInstallBase(originalInstallBase);
        }
    }

    [Fact]
    public void GetInstalledFilePathThrowsWhenNotFound()
    {
        Action action = () => Locations.GetInstalledFilePath("non-existent-file-" + Guid.NewGuid());
        action.Should().Throw<IOException>();
    }

    [Fact]
    public void SearchPath()
    {
        string? originalPath = Environment.GetEnvironmentVariable("PATH");
        using var tempDir1Obj = new TemporaryDirectory("locations-test");
        using var tempDir2Obj = new TemporaryDirectory("locations-test");
        string tempDir1 = tempDir1Obj.Path, tempDir2 = tempDir2Obj.Path;
        try
        {
            Environment.SetEnvironmentVariable("PATH", tempDir1 + Path.PathSeparator + Path.PathSeparator + tempDir2 + Path.DirectorySeparatorChar);

            Locations.GetSearchPath().Should().Equal(tempDir1, tempDir2 + Path.DirectorySeparatorChar);
            Locations.IsInSearchPath(tempDir1).Should().BeTrue();
            Locations.IsInSearchPath(tempDir2).Should().BeTrue(because: "trailing separators should be ignored");
            Locations.IsInSearchPath(Path.Combine(tempDir1, "sub")).Should().BeFalse();
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", originalPath);
        }
    }

    [Fact]
    public void GetSaveConfigPathNormalMode()
    {
        string path = Locations.GetSaveConfigPath("test-app", isFile: true, "subdir", "test.conf");
        path.Should().Be(Path.GetFullPath(Path.Combine(Locations.UserConfigDir, "test-app", "subdir", "test.conf")));
        Directory.Exists(Path.GetDirectoryName(path)).Should().BeTrue();
    }

    [Fact]
    public void GetSaveDataPathNormalMode()
    {
        string path = Locations.GetSaveDataPath("test-app", isFile: true, "subdir", "test-data");
        path.Should().Be(Path.GetFullPath(Path.Combine(Locations.UserDataDir, "test-app", "subdir", "test-data")));
        Directory.Exists(Path.GetDirectoryName(path)).Should().BeTrue();
    }

    [Fact]
    public void SystemDirsIgnoreEmptyAndRelativeEntries()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        string dir1 = Path.Combine(tempDir, "1"), dir2 = Path.Combine(tempDir, "2");
        string value = StringUtils.Join(Path.PathSeparator.ToString(), ["", dir1, "", "relative", "." + Path.DirectorySeparatorChar + "relative", dir2, ""]);

        using (new EnvironmentVariable("XDG_CONFIG_DIRS", value))
            Locations.SystemConfigDirs.Should().Be(dir1 + Path.PathSeparator + dir2);
        using (new EnvironmentVariable("XDG_DATA_DIRS", value))
            Locations.SystemDataDirs.Should().Be(dir1 + Path.PathSeparator + dir2);
    }

    [Fact]
    public void SystemDirsFallBackToDefault()
    {
        string defaultConfigDirs, defaultDataDirs;
        using (new EnvironmentVariable("XDG_CONFIG_DIRS", null))
            defaultConfigDirs = Locations.SystemConfigDirs;
        using (new EnvironmentVariable("XDG_DATA_DIRS", null))
            defaultDataDirs = Locations.SystemDataDirs;

        string value = Path.PathSeparator + "relative" + Path.PathSeparator;
        using (new EnvironmentVariable("XDG_CONFIG_DIRS", value))
            Locations.SystemConfigDirs.Should().Be(defaultConfigDirs);
        using (new EnvironmentVariable("XDG_DATA_DIRS", value))
            Locations.SystemDataDirs.Should().Be(defaultDataDirs);
    }

    [Fact]
    public void GetLoadPathsIgnoreEmptySystemDirs()
    {
        // An empty entry would cause this to be resolved relative to the current working directory
        string appName = "locations-test-" + Path.GetRandomFileName();
        string workingDirFile = Path.GetFullPath(Path.Combine(appName, "file"));

        using var tempDir = new TemporaryDirectory("locations-test");
        string systemDir = Path.Combine(tempDir, "system"), systemFile = Path.Combine(systemDir, appName, "file");
        try
        {
            foreach (string path in new[] {workingDirFile, systemFile})
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "test");
            }

            using (new EnvironmentVariable("XDG_CONFIG_DIRS", systemDir + Path.PathSeparator))
                Locations.GetLoadConfigPaths(appName, isFile: true, "file").Should().Equal(systemFile);
            using (new EnvironmentVariable("XDG_DATA_DIRS", systemDir + Path.PathSeparator))
                Locations.GetLoadDataPaths(appName, isFile: true, "file").Should().Equal(systemFile);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(workingDirFile)!, recursive: true);
        }
    }

    [Fact]
    public void GetSaveSystemConfigPathIgnoresEmptySystemDirs()
    {
        using var tempDir = new TemporaryDirectory("locations-test");
        Directory.CreateDirectory(Path.Combine(tempDir, "test-app")); // Creating missing machine-wide directories requires admin rights on Windows

        using (new EnvironmentVariable("XDG_CONFIG_DIRS", tempDir + Path.PathSeparator.ToString()))
        {
            Locations.GetSaveSystemConfigPath("test-app", isFile: true, "file")
                     .Should().Be(Path.Combine(tempDir, "test-app", "file"));
        }
    }

    /// <summary>
    /// Temporarily sets an environment variable for the current process.
    /// </summary>
    private sealed class EnvironmentVariable : IDisposable
    {
        private readonly string _name;
        private readonly string? _previousValue;

        public EnvironmentVariable(string name, string? value)
        {
            _name = name;
            _previousValue = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(_name, _previousValue);
    }
}
