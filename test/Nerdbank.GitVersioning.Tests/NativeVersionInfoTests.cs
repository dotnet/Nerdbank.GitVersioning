// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Build.Utilities;
using Nerdbank.GitVersioning.Tasks;
using Xunit;

public class NativeVersionInfoTests : IDisposable
{
    private readonly string outputDirectory;
    private readonly string outputFile;

    static NativeVersionInfoTests()
    {
        MSBuildExtensions.LoadMSBuild();
    }

    public NativeVersionInfoTests()
    {
        this.outputDirectory = Path.Combine(Path.GetTempPath(), $"nbgv-native-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.outputDirectory);
        this.outputFile = Path.Combine(this.outputDirectory, "version.h");
    }

    public void Dispose()
    {
        if (Directory.Exists(this.outputDirectory))
        {
            Directory.Delete(this.outputDirectory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Test]
    public void Execute_EscapesQuotesAndNewlinesInInformationalVersion()
    {
        var task = new NativeVersionInfo
        {
            OutputFile = new TaskItem(this.outputFile),
            CodeLanguage = "C++",
            ConfigurationType = "DynamicLibrary",
            AssemblyName = "NativeLib",
            AssemblyVersion = "1.2.0.0",
            AssemblyFileVersion = "1.2.3.0",
            AssemblyInformationalVersion = "1.2.3-beta\"\ninjected\\path",
            TargetFileName = "NativeLib.dll",
        };

        Assert.True(task.Execute());

        string generated = File.ReadAllText(this.outputFile);
        Assert.Contains("#define NBGV_INFORMATIONAL_VERSION NBGV_VERSION_STRING(\"1.2.3-beta\\\"\\ninjected\\\\path\")", generated);
        Assert.DoesNotContain("beta\"\n", generated);
    }

    [Test]
    public void Execute_LeavesValidInformationalVersionUnchanged()
    {
        var task = new NativeVersionInfo
        {
            OutputFile = new TaskItem(this.outputFile),
            CodeLanguage = "C++",
            ConfigurationType = "DynamicLibrary",
            AssemblyName = "NativeLib",
            AssemblyVersion = "1.2.0.0",
            AssemblyFileVersion = "1.2.3.0",
            AssemblyInformationalVersion = "1.2.3-beta+gabcdef",
            TargetFileName = "NativeLib.dll",
        };

        Assert.True(task.Execute());

        string generated = File.ReadAllText(this.outputFile);
        Assert.Contains("#define NBGV_INFORMATIONAL_VERSION NBGV_VERSION_STRING(\"1.2.3-beta+gabcdef\")", generated);
    }
}
