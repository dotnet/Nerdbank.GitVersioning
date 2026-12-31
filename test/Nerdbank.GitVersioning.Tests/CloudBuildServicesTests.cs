// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;
using Nerdbank.GitVersioning;
using Nerdbank.GitVersioning.CloudBuildServices;
using Xunit;

public class CloudBuildServicesTests
{
    [Test]
    public void AzurePipelines_EscapesBuildNumberAndVariables()
    {
        ICloudBuild cloudBuild = FindCloudBuild("##vso[build.updatebuildnumber]");
        var stdout = new StringWriter();

        cloudBuild.SetCloudBuildNumber("1.2.3-beta\n##vso[task.setvariable variable=Injected;]oops", stdout, TextWriter.Null);
        string buildNumberOutput = stdout.ToString();
        Assert.Contains("##vso[build.updatebuildnumber]1.2.3-beta%0A##vso[task.setvariable variable=Injected;]oops", buildNumberOutput);
        Assert.Equal(1, buildNumberOutput.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Length);

        stdout.GetStringBuilder().Clear();
        cloudBuild.SetCloudBuildVariable("GitBuildVersion", "1.2.3-beta\r\n%AZP25", stdout, TextWriter.Null);
        string output = stdout.ToString();
        Assert.Contains("##vso[task.setvariable variable=GitBuildVersion;]1.2.3-beta%0D%0A%AZP25AZP25", output);
        Assert.Contains("##vso[task.setvariable variable=GitBuildVersion;isOutput=true;]1.2.3-beta%0D%0A%AZP25AZP25", output);
    }

    [Test]
    public void AzurePipelines_LeavesValidValuesUnchanged()
    {
        ICloudBuild cloudBuild = FindCloudBuild("##vso[build.updatebuildnumber]");
        var stdout = new StringWriter();

        cloudBuild.SetCloudBuildNumber("1.2.3-beta+gabcdef", stdout, TextWriter.Null);
        Assert.Equal("##vso[build.updatebuildnumber]1.2.3-beta+gabcdef" + Environment.NewLine, stdout.ToString());

        stdout.GetStringBuilder().Clear();
        cloudBuild.SetCloudBuildVariable("GitBuildVersion", "1.2.3-beta", stdout, TextWriter.Null);
        Assert.Contains("##vso[task.setvariable variable=GitBuildVersion;]1.2.3-beta", stdout.ToString());
    }

    [Test]
    public void TeamCity_EscapesBuildNumberAndVariables()
    {
        ICloudBuild cloudBuild = FindCloudBuild("##teamcity[buildNumber");
        var stdout = new StringWriter();

        cloudBuild.SetCloudBuildNumber("1.2.3-beta']\n##teamcity[buildNumber 'injected", stdout, TextWriter.Null);
        Assert.Contains("##teamcity[buildNumber '1.2.3-beta|'|]|n##teamcity|[buildNumber |'injected']", stdout.ToString());

        stdout.GetStringBuilder().Clear();
        cloudBuild.SetCloudBuildVariable("GitBuildVersion", "1.2.3-beta']\n", stdout, TextWriter.Null);
        string output = stdout.ToString();
        Assert.Contains("##teamcity[setParameter name='GitBuildVersion' value='1.2.3-beta|'|]|n']", output);
        Assert.Contains("##teamcity[setParameter name='system.GitBuildVersion' value='1.2.3-beta|'|]|n']", output);
    }

    [Test]
    public void TeamCity_LeavesValidValuesUnchanged()
    {
        ICloudBuild cloudBuild = FindCloudBuild("##teamcity[buildNumber");
        var stdout = new StringWriter();

        cloudBuild.SetCloudBuildNumber("1.2.3-beta", stdout, TextWriter.Null);
        Assert.Equal("##teamcity[buildNumber '1.2.3-beta']" + Environment.NewLine, stdout.ToString());
    }

    [Test]
    public void AppVeyor_QuotesAndEscapesProcessArguments()
    {
        Assert.Equal("\"1.2.3-beta\"", CloudBuildEscaping.QuoteWindowsArgument("1.2.3-beta"));
        Assert.Equal("\"1.2.3-beta\\\"injected\"", CloudBuildEscaping.QuoteWindowsArgument("1.2.3-beta\"injected"));
        Assert.Equal("\"1.2.3-beta\\path\"", CloudBuildEscaping.QuoteWindowsArgument("1.2.3-beta\\path"));
        Assert.Equal("\"1.2.3-beta\\\\\"", CloudBuildEscaping.QuoteWindowsArgument("1.2.3-beta\\"));
    }

    [Test]
    public void Jenkins_ReplacesLineBreaksInBuildNumber()
    {
        ICloudBuild cloudBuild = FindCloudBuild("## GIT_VERSION:");
        var stdout = new StringWriter();
        string originalWorkspace = Environment.GetEnvironmentVariable("WORKSPACE");
        try
        {
            Environment.SetEnvironmentVariable("WORKSPACE", null);
            cloudBuild.SetCloudBuildNumber("1.2.3-beta\ninjected", stdout, TextWriter.Null);
            Assert.Equal("## GIT_VERSION: 1.2.3-beta injected" + Environment.NewLine, stdout.ToString());
        }
        finally
        {
            Environment.SetEnvironmentVariable("WORKSPACE", originalWorkspace);
        }
    }

    [Test]
    public void EscapeHelpers_PreserveValidAsciiValues()
    {
        const string version = "1.2.3-beta+gabcdef";
        Assert.Equal(version, CloudBuildEscaping.EscapeAzurePipelinesData(version));
        Assert.Equal(version, CloudBuildEscaping.EscapeAzurePipelinesProperty(version));
        Assert.Equal(version, CloudBuildEscaping.EscapeTeamCity(version));
        Assert.Equal(version, CloudBuildEscaping.ReplaceLineBreaks(version));
    }

    private static ICloudBuild FindCloudBuild(string commandMarker)
    {
        foreach (ICloudBuild cloudBuild in CloudBuild.SupportedCloudBuilds)
        {
            var stdout = new StringWriter();
            string originalUnitTest = Environment.GetEnvironmentVariable("_NBGV_UnitTest");
            string originalWorkspace = Environment.GetEnvironmentVariable("WORKSPACE");
            try
            {
                Environment.SetEnvironmentVariable("_NBGV_UnitTest", "true");
                Environment.SetEnvironmentVariable("WORKSPACE", null);
                cloudBuild.SetCloudBuildNumber("probe", stdout, TextWriter.Null);
            }
            finally
            {
                Environment.SetEnvironmentVariable("_NBGV_UnitTest", originalUnitTest);
                Environment.SetEnvironmentVariable("WORKSPACE", originalWorkspace);
            }

            if (stdout.ToString().Contains(commandMarker))
            {
                return cloudBuild;
            }
        }

        throw new InvalidOperationException($"No cloud build provider emitted '{commandMarker}'.");
    }
}
