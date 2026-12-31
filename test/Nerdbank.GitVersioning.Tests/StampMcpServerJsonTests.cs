// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Nerdbank.GitVersioning.Tasks;
using Xunit;

public class StampMcpServerJsonTests : IDisposable
{
    private readonly string directory;
    private readonly string sourceFile;
    private readonly string outputFile;

    static StampMcpServerJsonTests()
    {
        MSBuildExtensions.LoadMSBuild();
    }

    public StampMcpServerJsonTests()
    {
        this.directory = Path.Combine(Path.GetTempPath(), $"nbgv-mcp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.directory);
        this.sourceFile = Path.Combine(this.directory, "server.json");
        this.outputFile = Path.Combine(this.directory, "stamped.json");
        File.WriteAllText(this.sourceFile, "{\n  \"version\": \"0.0.0-placeholder\"\n}\n");
    }

    public void Dispose()
    {
        if (Directory.Exists(this.directory))
        {
            Directory.Delete(this.directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Test]
    public void Execute_EscapesJsonSpecialCharactersInVersion()
    {
        var task = new StampMcpServerJson
        {
            BuildEngine = new MockBuildEngine(),
            SourceServerJson = new TaskItem(this.sourceFile),
            OutputServerJson = new TaskItem(this.outputFile),
            Version = "1.2.3-beta\"\n\\injected",
        };

        Assert.True(task.Execute());

        string stamped = File.ReadAllText(this.outputFile);
        Assert.Contains("\"version\": \"1.2.3-beta\\\"\\n\\\\injected\"", stamped);
        Assert.DoesNotContain("beta\"\n", stamped);
    }

    [Test]
    public void Execute_LeavesValidVersionUnchanged()
    {
        var task = new StampMcpServerJson
        {
            BuildEngine = new MockBuildEngine(),
            SourceServerJson = new TaskItem(this.sourceFile),
            OutputServerJson = new TaskItem(this.outputFile),
            Version = "1.2.3-beta+gabcdef",
        };

        Assert.True(task.Execute());

        string stamped = File.ReadAllText(this.outputFile);
        Assert.Contains("\"version\": \"1.2.3-beta+gabcdef\"", stamped);
    }

    private sealed class MockBuildEngine : IBuildEngine
    {
        public bool ContinueOnError => false;

        public int LineNumberOfTaskNode => 0;

        public int ColumnNumberOfTaskNode => 0;

        public string ProjectFileOfTaskNode => string.Empty;

        public bool BuildProjectFile(string projectFileName, string[] targetNames, IDictionary globalProperties, IDictionary targetOutputs) => true;

        public void LogCustomEvent(CustomBuildEventArgs e)
        {
        }

        public void LogErrorEvent(BuildErrorEventArgs e)
        {
        }

        public void LogMessageEvent(BuildMessageEventArgs e)
        {
        }

        public void LogWarningEvent(BuildWarningEventArgs e)
        {
        }
    }
}
