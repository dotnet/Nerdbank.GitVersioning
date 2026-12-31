// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Nerdbank.GitVersioning;
using Newtonsoft.Json;
using Xunit;
using Version = System.Version;

#pragma warning disable SA1402 // File may only contain a single type
#pragma warning disable SA1649 // File name should match first type name

[Property("Engine", "Managed")]
[InheritsTests]
public class VersionFileManagedTests : VersionFileTests
{
    public VersionFileManagedTests()
        : base(TestOutputHelper.Instance)
    {
    }

    /// <inheritdoc/>
    protected override GitContext CreateGitContext(string path, string committish = null)
        => GitContext.Create(path, committish, engine: GitContext.Engine.ReadOnly);
}

[Property("Engine", "LibGit2")]
[InheritsTests]
public class VersionFileLibGit2Tests : VersionFileTests
{
    public VersionFileLibGit2Tests()
        : base(TestOutputHelper.Instance)
    {
    }

    /// <inheritdoc/>
    protected override GitContext CreateGitContext(string path, string committish = null)
        => GitContext.Create(path, committish, engine: GitContext.Engine.ReadWrite);
}

public abstract class VersionFileTests : RepoTestBase
{
    private string versionTxtPath;
    private string versionJsonPath;

    public VersionFileTests(ITestOutputHelper logger)
        : base(logger)
    {
        this.versionTxtPath = Path.Combine(this.RepoPath, VersionFile.TxtFileName);
        this.versionJsonPath = Path.Combine(this.RepoPath, VersionFile.JsonFileName);
    }

    [Test]
    public void IsVersionDefined_Commit()
    {
        this.InitializeSourceControl();
        this.AddCommits();
        Assert.False(this.Context.VersionFile.IsVersionDefined());

        this.WriteVersionFile();

        // Verify that we can find the version.txt file in the most recent commit,
        // But not in the initial commit.
        using GitContext tipContext = this.CreateGitContext(this.RepoPath, this.LibGit2Repository.Head.Commits.First().Sha);
        using GitContext initialContext = this.CreateGitContext(this.RepoPath, this.LibGit2Repository.Head.Commits.Last().Sha);
        Assert.True(tipContext.VersionFile.IsVersionDefined());
        Assert.False(initialContext.VersionFile.IsVersionDefined());
    }

    [Test]
    public void IsVersionDefined_String_ConsiderAncestorFolders()
    {
        // Construct a repo where versions are defined like this:
        /*   root <- 1.0
                a             (inherits 1.0)
                    b <- 1.1
                         c    (inherits 1.1)
        */
        this.Context.VersionFile.SetVersion(this.RepoPath, new Version(1, 0));
        string subDirA = Path.Combine(this.RepoPath, "a");
        string subDirAB = Path.Combine(subDirA, "b");
        string subDirABC = Path.Combine(subDirAB, "c");
        Directory.CreateDirectory(subDirABC);
        this.Context.VersionFile.SetVersion(subDirAB, new Version(1, 1));

        using GitContext subDirABCContext = this.CreateGitContext(subDirABC);
        using GitContext subDirABContext = this.CreateGitContext(subDirAB);
        using GitContext subDirAContext = this.CreateGitContext(subDirA);
        Assert.True(subDirABCContext.VersionFile.IsVersionDefined());
        Assert.True(subDirABContext.VersionFile.IsVersionDefined());
        Assert.True(subDirAContext.VersionFile.IsVersionDefined());
        Assert.True(this.Context.VersionFile.IsVersionDefined());
    }

    [Test]
    [Arguments("2.3", null, null, 0, null, @"{""version"":""2.3""}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Minor, 0, null, @"{""version"":""2.3"",""assemblyVersion"":""2.2""}")]
    [Arguments("2.3", "1.2.3", VersionOptions.VersionPrecision.Minor, 0, null, @"{""version"":""2.3"",""assemblyVersion"":{""version"":""1.2.3""}}")]
    [Arguments("2.3", "1.2.3.4", VersionOptions.VersionPrecision.Minor, 0, null, @"{""version"":""2.3"",""assemblyVersion"":{""version"":""1.2.3.4""}}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Minor, -1, new[] { "refs/heads/master" }, @"{""version"":""2.3"",""assemblyVersion"":""2.2"",""versionHeightOffset"":-1,""publicReleaseRefSpec"":[""refs/heads/master""]}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Minor, -1, new[] { "refs/heads/master" }, @"{""version"":""2.3"",""assemblyVersion"":""2.2"",""buildNumberOffset"":-1,""publicReleaseRefSpec"":[""refs/heads/master""]}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Minor, 0, null, @"{""version"":""2.3"",""assemblyVersion"":{""version"":""2.2""}}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Revision, 0, null, @"{""version"":""2.3"",""assemblyVersion"":{""version"":""2.2"", ""precision"":""revision""}}")]
    public void GetVersion_JsonCompatibility(string version, string assemblyVersion, object precision, int versionHeightOffset, string[] publicReleaseRefSpec, string json)
    {
        File.WriteAllText(Path.Combine(this.RepoPath, VersionFile.JsonFileName), json);

        VersionOptions options = this.Context.VersionFile.GetVersion();
        Assert.NotNull(options);
        Assert.Equal(version, options.Version?.ToString());
        Assert.Equal(assemblyVersion, options.AssemblyVersion?.Version?.ToString());
        Assert.Equal(precision, options.AssemblyVersion?.PrecisionOrDefault);
        Assert.Equal(versionHeightOffset, options.VersionHeightOffsetOrDefault);
        Assert.Equal(publicReleaseRefSpec, options.PublicReleaseRefSpec);
    }

    [Test]
    [Arguments("2.3", "")]
    [Arguments("2.3", null)]
    [Arguments("2.3", "-beta")]
    [Arguments("2.3.0", "")]
    [Arguments("2.3.0", "-rc")]
    public void SetVersion_GetVersionFromFile(string expectedVersion, string expectedPrerelease)
    {
        string pathWritten = this.Context.VersionFile.SetVersion(this.RepoPath, new Version(expectedVersion), expectedPrerelease);
        Assert.Equal(Path.Combine(this.RepoPath, VersionFile.JsonFileName), pathWritten);

        string actualFileContent = File.ReadAllText(pathWritten);
        this.Logger.WriteLine(actualFileContent);

        VersionOptions actualVersion = this.Context.VersionFile.GetVersion();

        Assert.Equal(new Version(expectedVersion), actualVersion.Version.Version);
        Assert.Equal(expectedPrerelease ?? string.Empty, actualVersion.Version.Prerelease);
    }

    [Test]
    [Arguments("true", "lf", "\n")]
    [Arguments("true", "crlf", "\r\n")]
    [Arguments("false", "lf", "")]
    public void SetVersion_RespectsEditorConfigFinalNewline(string insertFinalNewline, string endOfLine, string expectedFinalNewline)
    {
        File.WriteAllText(
            Path.Combine(this.RepoPath, ".editorconfig"),
            $"root = true{Environment.NewLine}[*.json]{Environment.NewLine}insert_final_newline = {insertFinalNewline}{Environment.NewLine}end_of_line = {endOfLine}{Environment.NewLine}");

        string pathWritten = this.Context.VersionFile.SetVersion(this.RepoPath, new Version(2, 3));
        string actualFileContent = File.ReadAllText(pathWritten);
        string actualFinalNewline = actualFileContent.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" :
                                    actualFileContent.EndsWith("\n", StringComparison.Ordinal) ? "\n" :
                                    actualFileContent.EndsWith("\r", StringComparison.Ordinal) ? "\r" :
                                    string.Empty;

        Assert.Equal(expectedFinalNewline, actualFinalNewline);
    }

    [Test]
    [Arguments("2.3", null, VersionOptions.VersionPrecision.Minor, 0, false, @"{""version"":""2.3""}")]
    [Arguments("2.3", null, VersionOptions.VersionPrecision.Minor, null, true, @"{""version"":""2.3"",""assemblyVersion"":{""precision"":""minor""},""inherit"":true}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Minor, 0, false, @"{""version"":""2.3"",""assemblyVersion"":""2.2""}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Minor, -1, false, @"{""version"":""2.3"",""assemblyVersion"":""2.2"",""versionHeightOffset"":-1}")]
    [Arguments("2.3", "2.2", VersionOptions.VersionPrecision.Revision, -1, false, @"{""version"":""2.3"",""assemblyVersion"":{""version"":""2.2"",""precision"":""revision""},""versionHeightOffset"":-1}")]
    public void SetVersion_WritesSimplestFile(string version, string assemblyVersion, VersionOptions.VersionPrecision? precision, int? versionHeightOffset, bool inherit, string expectedJson)
    {
        var versionOptions = new VersionOptions
        {
            Version = SemanticVersion.Parse(version),
            AssemblyVersion = assemblyVersion is not null || precision is not null ? new VersionOptions.AssemblyVersionOptions(assemblyVersion is not null ? new Version(assemblyVersion) : null, precision) : null,
            VersionHeightOffset = versionHeightOffset,
            Inherit = inherit,
        };
        string pathWritten = this.Context.VersionFile.SetVersion(this.RepoPath, versionOptions, includeSchemaProperty: false);
        string actualFileContent = File.ReadAllText(pathWritten);
        this.Logger.WriteLine(actualFileContent);

        string normalizedFileContent = JsonConvert.SerializeObject(JsonConvert.DeserializeObject(actualFileContent));
        Assert.Equal(expectedJson, normalizedFileContent);
    }

    [Test]
    public void SetVersion_PathFilters_OutsideGitRepo()
    {
        var versionOptions = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
            PathFilters = new[]
            {
                new FilterPath("./foo", string.Empty),
            },
        };

        this.Context.VersionFile.SetVersion(this.RepoPath, versionOptions);
    }

    [Test]
    public void SetVersion_PathFilters_DifferentRelativePaths()
    {
        this.InitializeSourceControl();

        var versionOptions = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
            PathFilters = new[]
            {
                new FilterPath("./foo", "bar"),
                new FilterPath("/absolute", "bar"),
            },
        };
        var expected = versionOptions.PathFilters.Select(x => x.RepoRelativePath).ToList();

        string projectDirectory = Path.Combine(this.RepoPath, "quux");
        this.Context.VersionFile.SetVersion(projectDirectory, versionOptions);

        using GitContext projectContext = this.CreateGitContext(projectDirectory);
        VersionOptions actualVersionOptions = projectContext.VersionFile.GetVersion();
        var actual = actualVersionOptions.PathFilters.Select(x => x.RepoRelativePath).ToList();
        Assert.Equal(expected, actual);
    }

    [Test]
    public void SetVersion_PathFilters_InheritRelativePaths()
    {
        this.InitializeSourceControl();

        var rootVersionOptions = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
            PathFilters = new[]
            {
                new FilterPath("./root-file.txt", string.Empty),
                new FilterPath("/absolute", string.Empty),
            },
        };
        this.Context.VersionFile.SetVersion(this.RepoPath, rootVersionOptions);

        var versionOptions = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
            Inherit = true,
        };
        string projectDirectory = Path.Combine(this.RepoPath, "quux");
        this.Context.VersionFile.SetVersion(projectDirectory, versionOptions);

        var expected = rootVersionOptions.PathFilters.Select(x => x.RepoRelativePath).ToList();

        using GitContext projectContext = this.CreateGitContext(projectDirectory);
        VersionOptions actualVersionOptions = projectContext.VersionFile.GetVersion();
        var actual = actualVersionOptions.PathFilters.Select(x => x.RepoRelativePath).ToList();
        Assert.Equal(expected, actual);
    }

    [Test]
    public void SetVersion_PathFilters_InheritOverride()
    {
        this.InitializeSourceControl();

        var rootVersionOptions = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
            PathFilters = new[]
            {
                new FilterPath("./root-file.txt", string.Empty),
                new FilterPath("/absolute", string.Empty),
            },
        };
        this.Context.VersionFile.SetVersion(this.RepoPath, rootVersionOptions);

        var versionOptions = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
            Inherit = true,
            PathFilters = new[]
            {
                new FilterPath("./project-file.txt", "quux"),
                new FilterPath("/absolute", "quux"),
            },
        };
        string projectDirectory = Path.Combine(this.RepoPath, "quux");
        this.Context.VersionFile.SetVersion(projectDirectory, versionOptions);

        var expected = versionOptions.PathFilters.Select(x => x.RepoRelativePath).ToList();

        using GitContext projectContext = this.CreateGitContext(projectDirectory);
        VersionOptions actualVersionOptions = projectContext.VersionFile.GetVersion();
        var actual = actualVersionOptions.PathFilters.Select(x => x.RepoRelativePath).ToList();
        Assert.Equal(expected, actual);
    }

    [Test]
    [Arguments(@"{""cloudBuild"":{""buildNumber"":{""enabled"":false,""includeCommitId"":{""when"":""nonPublicReleaseOnly"",""where"":""buildMetadata""}}}}", @"{}")]
    [Arguments(@"{""cloudBuild"":{""buildNumber"":{""enabled"":true,""includeCommitId"":{""when"":""nonPublicReleaseOnly"",""where"":""buildMetadata""}}}}", @"{""cloudBuild"":{""buildNumber"":{""enabled"":true}}}")]
    [Arguments(@"{""cloudBuild"":{""buildNumber"":{""enabled"":true,""includeCommitId"":{""when"":""always"",""where"":""buildMetadata""}}}}", @"{""cloudBuild"":{""buildNumber"":{""enabled"":true,""includeCommitId"":{""when"":""always""}}}}")]
    [Arguments(@"{""cloudBuild"":{""buildNumber"":{""enabled"":true,""includeCommitId"":{""when"":""nonPublicReleaseOnly"",""where"":""fourthVersionComponent""}}}}", @"{""cloudBuild"":{""buildNumber"":{""enabled"":true,""includeCommitId"":{""where"":""fourthVersionComponent""}}}}")]
    [Arguments(@"{""cloudBuild"":{""setVersionVariables"":true}}", @"{}")]
    [Arguments(@"{""cloudBuild"":{""setAllVariables"":false}}", @"{}")]
    [Arguments(@"{""release"":{""increment"":""minor""}}", @"{}")]
    [Arguments(@"{""release"":{""branchName"":""v{version}""}}", @"{}")]
    [Arguments(@"{""release"":{""firstUnstableTag"":""alpha""}}", @"{}")]
    [Arguments(@"{""release"":{""gitCommitIdPrefix"":""g""}}", @"{}")]
    [Arguments(@"{""release"":{""firstUnstableTag"":""tag""}}", @"{""release"":{""firstUnstableTag"":""tag""}}")]
    [Arguments(@"{""release"":{""branchName"":""v{version}"",""versionIncrement"":""minor"",""firstUnstableTag"":""alpha""}}", @"{}")]
    [Arguments(@"{""release"":{""versionIncrement"":""major""}}", @"{""release"":{""versionIncrement"":""major""}}")]
    [Arguments(@"{""release"":{""branchName"":""someName""}}", @"{""release"":{""branchName"":""someName""}}")]
    [Arguments(@"{""release"":{""branchName"":""someName"",""versionIncrement"":""major""}}", @"{""release"":{""branchName"":""someName"",""versionIncrement"":""major""}}")]
    [Arguments(@"{""release"":{""branchName"":""someName"",""versionIncrement"":""major"",""firstUnstableTag"":""alpha""}}", @"{""release"":{""branchName"":""someName"",""versionIncrement"":""major""}}")]
    [Arguments(@"{""release"":{""branchName"":""someName"",""versionIncrement"":""major"",""firstUnstableTag"":""pre""}}", @"{""release"":{""branchName"":""someName"",""versionIncrement"":""major"",""firstUnstableTag"":""pre""}}")]
    public void JsonMinification(string full, string minimal)
    {
        JsonSerializerSettings settings = VersionOptions.GetJsonSettings();
        settings.Formatting = Formatting.None;

        // Assert that the two representations are equivalent.
        VersionOptions fullVersion = JsonConvert.DeserializeObject<VersionOptions>(full, settings);
        VersionOptions minimalVersion = JsonConvert.DeserializeObject<VersionOptions>(minimal, settings);
        Assert.Equal(fullVersion, minimalVersion);

        string fullVersionSerialized = JsonConvert.SerializeObject(fullVersion, settings);
        Assert.Equal(minimal, fullVersionSerialized);
    }

    [Test]
    public void GetVersion_CanReadSpecConformantJsonFile()
    {
        File.WriteAllText(Path.Combine(this.RepoPath, VersionFile.JsonFileName), "{ version: \"1.2-pre\" }");
        VersionOptions actualVersion = this.Context.VersionFile.GetVersion();
        Assert.NotNull(actualVersion);
        Assert.Equal(new Version(1, 2), actualVersion.Version.Version);
        Assert.Equal("-pre", actualVersion.Version.Prerelease);
    }

    [Test]
    public void GetVersion_CanReadSpecConformantTxtFile_SingleLine()
    {
        File.WriteAllText(Path.Combine(this.RepoPath, VersionFile.TxtFileName), "1.2-pre");
        VersionOptions actualVersion = this.Context.VersionFile.GetVersion();
        Assert.NotNull(actualVersion);
        Assert.Equal(new Version(1, 2), actualVersion.Version.Version);
        Assert.Equal("-pre", actualVersion.Version.Prerelease);
    }

    [Test]
    public void GetVersion_CanReadSpecConformantTxtFile_MultiLine()
    {
        File.WriteAllText(Path.Combine(this.RepoPath, VersionFile.TxtFileName), "1.2\n-pre");
        VersionOptions actualVersion = this.Context.VersionFile.GetVersion();
        Assert.NotNull(actualVersion);
        Assert.Equal(new Version(1, 2), actualVersion.Version.Version);
        Assert.Equal("-pre", actualVersion.Version.Prerelease);
    }

    [Test]
    public void GetVersion_CanReadSpecConformantTxtFile_MultiLineNoHyphen()
    {
        File.WriteAllText(Path.Combine(this.RepoPath, VersionFile.TxtFileName), "1.2\npre");
        VersionOptions actualVersion = this.Context.VersionFile.GetVersion();
        Assert.NotNull(actualVersion);
        Assert.Equal(new Version(1, 2), actualVersion.Version.Version);
        Assert.Equal("-pre", actualVersion.Version.Prerelease);
    }

    [Test]
    public void GetVersion_Commit()
    {
        Assert.Null(this.Context.VersionFile.GetVersion());
        Assert.False(this.Context.VersionFile.IsVersionDefined());

        this.InitializeSourceControl();
        this.WriteVersionFile();
        VersionOptions fromCommit = this.Context.VersionFile.GetVersion();
        VersionOptions fromFile = this.Context.VersionFile.GetVersion();
        Assert.NotNull(fromCommit);
        Assert.Equal(fromFile, fromCommit);
    }

    [Test]
    public void GetVersion_String_FindsNearestFileInAncestorDirectories()
    {
        // Construct a repo where versions are defined like this:
        /*   root <- 1.0
                a             (inherits 1.0)
                    b <- 1.1
                         c    (inherits 1.1)
        */
        var rootVersionSpec = new VersionOptions { Version = SemanticVersion.Parse("1.0") };
        var subdirVersionSpec = new VersionOptions { Version = SemanticVersion.Parse("1.1") };

        this.Context.VersionFile.SetVersion(this.RepoPath, rootVersionSpec);
        string subDirA = Path.Combine(this.RepoPath, "a");
        string subDirAB = Path.Combine(subDirA, "b");
        string subDirABC = Path.Combine(subDirAB, "c");
        Directory.CreateDirectory(subDirABC);
        this.Context.VersionFile.SetVersion(subDirAB, new Version(1, 1));
        this.InitializeSourceControl();
        string commit = this.LibGit2Repository.Head.Commits.First().Sha;

        this.AssertPathHasVersion(commit, subDirABC, subdirVersionSpec);
        this.AssertPathHasVersion(commit, subDirAB, subdirVersionSpec);
        this.AssertPathHasVersion(commit, subDirA, rootVersionSpec);
        this.AssertPathHasVersion(commit, this.RepoPath, rootVersionSpec);
    }

    [Test]
    public void GetVersion_String_FindsNearestFileInAncestorDirectories_WithAssemblyVersion()
    {
        // Construct a repo where versions are defined like this:
        /*   root <- 14.0
                a             (inherits 14.0)
                    b <- 11.0
                         c    (inherits 11.0)
        */
        var rootVersionSpec = new VersionOptions
        {
            Version = SemanticVersion.Parse("14.1"),
            AssemblyVersion = new VersionOptions.AssemblyVersionOptions(new Version(14, 0)),
        };
        var subdirVersionSpec = new VersionOptions { Version = SemanticVersion.Parse("11.0") };

        this.Context.VersionFile.SetVersion(this.RepoPath, rootVersionSpec);
        string subDirA = Path.Combine(this.RepoPath, "a");
        string subDirAB = Path.Combine(subDirA, "b");
        string subDirABC = Path.Combine(subDirAB, "c");
        Directory.CreateDirectory(subDirABC);
        this.Context.VersionFile.SetVersion(subDirAB, subdirVersionSpec);
        this.InitializeSourceControl();
        string commit = this.LibGit2Repository.Head.Commits.First().Sha;

        this.AssertPathHasVersion(commit, subDirABC, subdirVersionSpec);
        this.AssertPathHasVersion(commit, subDirAB, subdirVersionSpec);
        this.AssertPathHasVersion(commit, subDirA, rootVersionSpec);
        this.AssertPathHasVersion(commit, this.RepoPath, rootVersionSpec);
    }

    [Test]
    public void GetVersion_ReadReleaseSettings_VersionIncrement()
    {
        string json = @"{ ""version"" : ""1.2"", ""release"" : { ""versionIncrement"" : ""major""  } }";
        string path = Path.Combine(this.RepoPath, "version.json");
        File.WriteAllText(path, json);

        VersionOptions versionOptions = this.Context.VersionFile.GetVersion();

        Assert.NotNull(versionOptions.Release);
        Assert.NotNull(versionOptions.Release.VersionIncrement);
        Assert.Equal(VersionOptions.ReleaseVersionIncrement.Major, versionOptions.Release.VersionIncrement);
    }

    [Test]
    public void GetVersion_ReadReleaseSettings_FirstUnstableTag()
    {
        string json = @"{ ""version"" : ""1.2"", ""release"" : { ""firstUnstableTag"" : ""preview""  } }";
        string path = Path.Combine(this.RepoPath, "version.json");
        File.WriteAllText(path, json);

        VersionOptions versionOptions = this.Context.VersionFile.GetVersion();

        Assert.NotNull(versionOptions.Release);
        Assert.NotNull(versionOptions.Release.FirstUnstableTag);
        Assert.Equal("preview", versionOptions.Release.FirstUnstableTag);
    }

    [Test]
    public void GetVersion_ReadReleaseSettings_BranchName()
    {
        string json = @"{ ""version"" : ""1.2"", ""release"" : { ""branchName"" : ""someValue{version}""  } }";
        string path = Path.Combine(this.RepoPath, "version.json");
        File.WriteAllText(path, json);

        VersionOptions versionOptions = this.Context.VersionFile.GetVersion();

        Assert.NotNull(versionOptions.Release);
        Assert.NotNull(versionOptions.Release.BranchName);
        Assert.Equal("someValue{version}", versionOptions.Release.BranchName);
    }

    [Test]
    public void GetVersion_ReadPathFilters()
    {
        this.InitializeSourceControl();

        string json = @"{ ""version"" : ""1.2"", ""pathFilters"" : [ "":/root.txt"", ""./hello"" ] }";
        string path = Path.Combine(this.RepoPath, "version.json");
        File.WriteAllText(path, json);

        string repoRelativeBaseDirectory = ".";
        VersionOptions versionOptions = this.Context.VersionFile.GetVersion();

        Assert.NotNull(versionOptions.PathFilters);
        Assert.Equal(new[] { "/root.txt", "./hello" }, versionOptions.PathFilters.Select(fp => fp.ToPathSpec(repoRelativeBaseDirectory)));
    }

    [Test]
    public void GetVersion_WithPathFiltersOutsideOfGitRepo()
    {
        string json = @"{ ""version"" : ""1.2"", ""pathFilters"" : [ ""."" ] }";
        string path = Path.Combine(this.RepoPath, "version.json");
        File.WriteAllText(path, json);

        this.Context.VersionFile.GetVersion();
    }

    [Test]
    public void GetVersion_String_MissingFile()
    {
        Assert.Null(this.Context.VersionFile.GetVersion());
    }

    [Test]
    public void VersionJson_InheritButNoParentFileFound()
    {
        this.InitializeSourceControl();
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
                Version = SemanticVersion.Parse("14.2"),
            });
        Assert.Throws<InvalidOperationException>(() => this.Context.VersionFile.GetVersion());
    }

    [Test]
    public void VersionJson_DoNotInheritButNoVersionSpecified()
    {
        this.InitializeSourceControl();
        Assert.Throws<ArgumentException>(() => this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = false,
            }));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void VersionJson_Inheritance(bool commitInSourceControl)
    {
        if (commitInSourceControl)
        {
            this.InitializeSourceControl();
        }

        VersionOptions level1, level2, level3, level2NoInherit, level2InheritButResetVersion;
        this.WriteVersionFile(
            level1 = new VersionOptions
            {
                Version = SemanticVersion.Parse("14.2"),
                AssemblyVersion = new VersionOptions.AssemblyVersionOptions { Precision = VersionOptions.VersionPrecision.Major },
            });
        this.WriteVersionFile(
            level2 = new VersionOptions
            {
                Inherit = true,
                AssemblyVersion = new VersionOptions.AssemblyVersionOptions { Precision = VersionOptions.VersionPrecision.Minor },
            },
            "foo");
        this.WriteVersionFile(
            level3 = new VersionOptions
            {
                Inherit = true,
                VersionHeightOffset = 1,
            },
            "foo/bar");
        this.WriteVersionFile(
            level2NoInherit = new VersionOptions
            {
                Version = SemanticVersion.Parse("10.1"),
            },
            "noInherit");
        this.WriteVersionFile(
            level2InheritButResetVersion = new VersionOptions
            {
                Inherit = true,
                Version = SemanticVersion.Parse("8.2"),
            },
            "inheritWithVersion");

        VersionOptions GetOption(string path)
        {
            using GitContext context = this.CreateGitContext(Path.Combine(this.RepoPath, path));
            return context.VersionFile.GetVersion();
        }

        VersionOptions level1Options = GetOption(string.Empty);
        Assert.False(level1Options.Inherit);

        VersionOptions level2Options = GetOption("foo");
        Assert.Equal(level1.Version.Version.Major, level2Options.Version.Version.Major);
        Assert.Equal(level1.Version.Version.Minor, level2Options.Version.Version.Minor);
        Assert.Equal(level2.AssemblyVersion.Precision, level2Options.AssemblyVersion.Precision);

        VersionOptions level3Options = GetOption("foo/bar");
        Assert.Equal(level1.Version.Version.Major, level3Options.Version.Version.Major);
        Assert.Equal(level1.Version.Version.Minor, level3Options.Version.Version.Minor);
        Assert.Equal(level2.AssemblyVersion.Precision, level3Options.AssemblyVersion.Precision);
        Assert.Equal(level2.AssemblyVersion.Precision, level3Options.AssemblyVersion.Precision);
        Assert.Equal(level3.VersionHeightOffset, level3Options.VersionHeightOffset);

        VersionOptions level2NoInheritOptions = GetOption("noInherit");
        Assert.Equal(level2NoInherit.Version, level2NoInheritOptions.Version);
        Assert.Equal(VersionOptions.DefaultVersionPrecision, level2NoInheritOptions.AssemblyVersionOrDefault.PrecisionOrDefault);
        Assert.False(level2NoInheritOptions.Inherit);

        VersionOptions level2InheritButResetVersionOptions = GetOption("inheritWithVersion");
        Assert.Equal(level2InheritButResetVersion.Version, level2InheritButResetVersionOptions.Version);

        if (commitInSourceControl)
        {
            int totalCommits = this.LibGit2Repository.Head.Commits.Count();

            // The version height should be the same for all those that inherit the version from the base,
            // even though the inheriting files were introduced in successive commits.
            Assert.Equal(totalCommits, this.GetVersionHeight());
            Assert.Equal(totalCommits, this.GetVersionHeight("foo"));
            Assert.Equal(totalCommits, this.GetVersionHeight("foo/bar"));

            // These either don't inherit, or inherit but reset versions, so the commits were reset.
            Assert.Equal(2, this.GetVersionHeight("noInherit"));
            Assert.Equal(1, this.GetVersionHeight("inheritWithVersion"));
        }
    }

    [Test]
    public void GetVersion_ProducesAbsolutePath()
    {
        this.InitializeSourceControl();
        this.WriteVersionFile();
        Assert.NotNull(this.Context.VersionFile.GetVersion(VersionFileRequirements.Default, out VersionFileLocations locations));
        Assert.True(Path.IsPathRooted(locations.NonInheritingVersionDirectory));
        Assert.True(Path.IsPathRooted(locations.VersionSpecifyingVersionDirectory));
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public void GetVersion_ReadNuGetPackageVersionSettings_SemVer(int semVer)
    {
        string json = $@"{{ ""version"" : ""1.0"", ""nugetPackageVersion"" : {{ ""semVer"" : {semVer}  }} }}";
        string path = Path.Combine(this.RepoPath, "version.json");
        File.WriteAllText(path, json);

        VersionOptions versionOptions = this.Context.VersionFile.GetVersion();

        Assert.NotNull(versionOptions.NuGetPackageVersion);
        Assert.NotNull(versionOptions.NuGetPackageVersion.SemVer);
        Assert.Equal(semVer, versionOptions.NuGetPackageVersion.SemVer);
    }

    [Test]
    [MatrixDataSource]
    public void GetVersion_ReadNuGetPackageVersionSettings_Precision(VersionOptions.VersionPrecision precision)
    {
        string json = $@"{{ ""version"" : ""1.0"", ""nugetPackageVersion"" : {{ ""precision"" : ""{precision}""  }} }}";
        string path = Path.Combine(this.RepoPath, "version.json");
        File.WriteAllText(path, json);

        VersionOptions versionOptions = this.Context.VersionFile.GetVersion();

        Assert.NotNull(versionOptions.NuGetPackageVersion);
        Assert.NotNull(versionOptions.NuGetPackageVersion.Precision);
        Assert.Equal(precision, versionOptions.NuGetPackageVersion.Precision);
    }

    [Test]
    public void GetVersion_CaseInsensitivePathMatching_Simple()
    {
        // Simple test to debug the issue
        this.InitializeSourceControl();

        // Create a version.json file using the standard test method
        this.WriteVersionFile(new VersionOptions { Version = new SemanticVersion("1.0.0") });

        // Test reading from the root - this should work
        VersionOptions actualVersionOptions = this.GetVersionOptions();
        Assert.NotNull(actualVersionOptions);
        Assert.Equal("1.0.0", actualVersionOptions.Version.ToString());
    }

    [Test]
    public void GetVersion_CaseInsensitivePathMatching()
    {
        // This test verifies that when a project's repo-relative path case doesn't match
        // what git records, we still find the version.json file through case-insensitive fallback.
        this.InitializeSourceControl();

        // Create a version.json file in a subdirectory using the standard method
        string subDirPath = "MyProject";
        this.WriteVersionFile(
            new VersionOptions
            {
                Version = new SemanticVersion("1.2.3"),
                VersionHeightOffset = 10,
            },
            subDirPath);

        // Configure the git repository for case-insensitive matching
        // This simulates a Windows/macOS environment where the filesystem is case-insensitive
        string gitConfigPath = Path.Combine(this.RepoPath, ".git", "config");
        string configContent = File.ReadAllText(gitConfigPath);
        if (!configContent.Contains("[core]"))
        {
            configContent += "\n[core]\n\tignorecase = true\n";
        }
        else if (!configContent.Contains("ignorecase"))
        {
            configContent = configContent.Replace("[core]", "[core]\n\tignorecase = true");
        }

        File.WriteAllText(gitConfigPath, configContent);

        // First test: Get the version from the actual path with correct casing
        VersionOptions actualVersionOptions = this.GetVersionOptions(subDirPath);

        // Verify we found the version file and it has the expected version
        Assert.NotNull(actualVersionOptions);
        Assert.Equal("1.2.3", actualVersionOptions.Version.ToString());
        Assert.Equal(10, actualVersionOptions.VersionHeightOffset);

        // Second test: Now test with different casing in the path - this should work
        // when core.ignorecase is true, because GetTreeEntry should fall back
        // to case-insensitive matching
        VersionOptions actualVersionOptionsWithDifferentCase = this.GetVersionOptions("myproject");

        // This should also find the version file despite the case difference.
        Assert.NotNull(actualVersionOptionsWithDifferentCase);
        Assert.Equal("1.2.3", actualVersionOptionsWithDifferentCase.Version.ToString());
        Assert.Equal(10, actualVersionOptionsWithDifferentCase.VersionHeightOffset);
    }

    [Test]
    public void Prerelease_AddedToInheritedVersion()
    {
        // Arrange: Create a parent version.json with a stable version
        VersionOptions parent = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
        };
        this.WriteVersionFile(parent);

        // Create a child version.json that inherits and adds a prerelease tag
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
                Prerelease = "beta",
            },
            "child");

        // Act: Get the version from the child directory
        using GitContext context = this.CreateGitContext(Path.Combine(this.RepoPath, "child"));
        VersionOptions childOptions = context.VersionFile.GetVersion();

        // Assert: The child should have the inherited version with the beta prerelease tag
        Assert.NotNull(childOptions);
        Assert.Equal("1.2-beta", childOptions.Version.ToString());
        Assert.False(childOptions.Inherit); // Inherit should be false after merging
        Assert.Null(childOptions.Prerelease); // Prerelease should be null after being applied
    }

    [Test]
    public void Prerelease_SuppressesInheritedPrerelease()
    {
        // Arrange: Create a parent version.json with a prerelease version
        VersionOptions parent = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2-alpha"),
        };
        this.WriteVersionFile(parent);

        // Create a child version.json that inherits and suppresses the prerelease tag
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
                Prerelease = string.Empty,
            },
            "child");

        // Act: Get the version from the child directory
        using GitContext context = this.CreateGitContext(Path.Combine(this.RepoPath, "child"));
        VersionOptions childOptions = context.VersionFile.GetVersion();

        // Assert: The child should have the inherited version without prerelease tag
        Assert.NotNull(childOptions);
        Assert.Equal("1.2", childOptions.Version.ToString());
        Assert.False(childOptions.Inherit);
        Assert.Null(childOptions.Prerelease);
    }

    [Test]
    public void Prerelease_InheritsAsIs_WhenNotSpecified()
    {
        // Arrange: Create a parent version.json with a prerelease version
        VersionOptions parent = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2-rc"),
        };
        this.WriteVersionFile(parent);

        // Create a child version.json that inherits without specifying prerelease
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
            },
            "child");

        // Act: Get the version from the child directory
        using GitContext context = this.CreateGitContext(Path.Combine(this.RepoPath, "child"));
        VersionOptions childOptions = context.VersionFile.GetVersion();

        // Assert: The child should have the inherited version with the rc prerelease tag
        Assert.NotNull(childOptions);
        Assert.Equal("1.2-rc", childOptions.Version.ToString());
        Assert.False(childOptions.Inherit);
    }

    [Test]
    public void Prerelease_ThrowsWhen_VersionAlreadyHasPrerelease()
    {
        // Arrange: Create a parent version.json with a stable version
        VersionOptions parent = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
        };
        this.WriteVersionFile(parent);

        // Create a child version.json that specifies both version with prerelease AND prerelease property
        // This creates an invalid state that should throw when read.
        // Note: We manually create the JSON here (rather than using WriteVersionFile) because
        // this is an intentionally invalid configuration that cannot be represented through the API.
        string childPath = Path.Combine(this.RepoPath, "child");
        Directory.CreateDirectory(childPath);
        string versionJsonPath = Path.Combine(childPath, "version.json");
        string invalidJson = "{ \"inherit\": true, \"version\": \"1.2-alpha\", \"prerelease\": \"beta\" }";
        File.WriteAllText(versionJsonPath, invalidJson);

        // Act & Assert: Attempting to get the version should throw
        using GitContext context = this.CreateGitContext(childPath);
        Assert.Throws<InvalidOperationException>(() => context.VersionFile.GetVersion());
    }

    [Test]
    public void Prerelease_ThrowsWhen_InheritedVersionHasPrereleaseAndChildSpecifiesPrerelease()
    {
        // Arrange: Create a parent version.json with a prerelease version
        VersionOptions parent = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2-alpha"),
        };
        this.WriteVersionFile(parent);

        // Create a child version.json that tries to override the prerelease with a non-empty value
        // This should throw because you can't override a non-empty prerelease with another non-empty value
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
                Prerelease = "beta",
            },
            "child");

        // Act & Assert: Attempting to get the version should throw
        using GitContext context = this.CreateGitContext(Path.Combine(this.RepoPath, "child"));
        Assert.Throws<InvalidOperationException>(() => context.VersionFile.GetVersion());
    }

    [Test]
    public void Prerelease_MultiLevel_Inheritance()
    {
        // Arrange: Create a three-level hierarchy
        // Level 1 (root): stable version
        this.WriteVersionFile(new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
        });

        // Level 2: inherits and adds beta tag
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
                Prerelease = "beta",
            },
            "level2");

        // Level 3: inherits from level 2 (which already has beta applied)
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
            },
            "level2/level3");

        // Act: Get versions from each level
        using GitContext level1Context = this.CreateGitContext(this.RepoPath);
        using GitContext level2Context = this.CreateGitContext(Path.Combine(this.RepoPath, "level2"));
        using GitContext level3Context = this.CreateGitContext(Path.Combine(this.RepoPath, "level2/level3"));

        VersionOptions level1Options = level1Context.VersionFile.GetVersion();
        VersionOptions level2Options = level2Context.VersionFile.GetVersion();
        VersionOptions level3Options = level3Context.VersionFile.GetVersion();

        // Assert
        Assert.Equal("1.2", level1Options.Version.ToString());
        Assert.Equal("1.2-beta", level2Options.Version.ToString());
        Assert.Equal("1.2-beta", level3Options.Version.ToString());
    }

    [Test]
    public void Prerelease_WithoutHyphen_IsHandledCorrectly()
    {
        // Arrange: Create a parent version.json with a stable version
        VersionOptions parent = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
        };
        this.WriteVersionFile(parent);

        // Create a child version.json with prerelease without hyphen (should be added automatically)
        this.WriteVersionFile(
            new VersionOptions
            {
                Inherit = true,
                Prerelease = "alpha", // No hyphen
            },
            "child");

        // Act
        using GitContext context = this.CreateGitContext(Path.Combine(this.RepoPath, "child"));
        VersionOptions childOptions = context.VersionFile.GetVersion();

        // Assert: The hyphen should be added automatically
        Assert.Equal("1.2-alpha", childOptions.Version.ToString());
    }

    [Test]
    public void Prerelease_RejectsMalformedInheritedValue()
    {
        VersionOptions parent = new VersionOptions
        {
            Version = SemanticVersion.Parse("1.2"),
        };
        this.WriteVersionFile(parent);

        string childDirectory = Path.Combine(this.RepoPath, "child");
        Directory.CreateDirectory(childDirectory);
        File.WriteAllText(
            Path.Combine(childDirectory, VersionFile.JsonFileName),
            "{ \"inherit\": true, \"prerelease\": \"beta\\\";injected\" }");

        using GitContext context = this.CreateGitContext(childDirectory);
        Assert.Throws<ArgumentException>(() => context.VersionFile.GetVersion());
    }

    [Test]
    public void GitCommitIdPrefix_RejectsMalformedValueFromVersionJson()
    {
        File.WriteAllText(
            this.versionJsonPath,
            "{ \"version\": \"1.2\", \"gitCommitIdPrefix\": \"g;injected\" }");

        using GitContext context = this.CreateGitContext(this.RepoPath);
        JsonSerializationException ex = Assert.Throws<JsonSerializationException>(() => context.VersionFile.GetVersion());
        Assert.IsType<ArgumentException>(ex.InnerException);
    }

    private void AssertPathHasVersion(string committish, string absolutePath, VersionOptions expected)
    {
        VersionOptions actual = this.GetVersionOptions(absolutePath, committish);
        Assert.Equal(expected, this.GetVersionOptions(absolutePath, committish));
    }
}
