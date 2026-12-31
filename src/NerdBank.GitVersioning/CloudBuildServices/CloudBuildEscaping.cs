// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text;

namespace Nerdbank.GitVersioning.CloudBuildServices;

/// <summary>
/// Escapes values interpolated into cloud-build logging commands and process arguments.
/// </summary>
internal static class CloudBuildEscaping
{
    /// <summary>
    /// Escapes a value for an Azure Pipelines logging command data segment.
    /// </summary>
    /// <param name="value">The value to escape.</param>
    /// <returns>The escaped value.</returns>
    /// <remarks>
    /// Azure Pipelines requires <c>%</c>, CR, and LF to be encoded so that a value cannot
    /// terminate the command or inject additional commands. See
    /// <see href="https://learn.microsoft.com/azure/devops/pipelines/scripts/logging-commands"/>.
    /// </remarks>
    internal static string EscapeAzurePipelinesData(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        return value
            .Replace("%", "%AZP25")
            .Replace("\r", "%0D")
            .Replace("\n", "%0A");
    }

    /// <summary>
    /// Escapes a value for an Azure Pipelines logging command property.
    /// </summary>
    /// <param name="value">The value to escape.</param>
    /// <returns>The escaped value.</returns>
    internal static string EscapeAzurePipelinesProperty(string value)
    {
        return EscapeAzurePipelinesData(value)
            .Replace("]", "%5D")
            .Replace(";", "%3B");
    }

    /// <summary>
    /// Escapes a value for a TeamCity service message.
    /// </summary>
    /// <param name="value">The value to escape.</param>
    /// <returns>The escaped value.</returns>
    /// <remarks>
    /// TeamCity uses <c>|</c> as the escape character. See
    /// <see href="https://www.jetbrains.com/help/teamcity/service-messages.html"/>.
    /// </remarks>
    internal static string EscapeTeamCity(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            switch (c)
            {
                case '|':
                    builder.Append("||");
                    break;
                case '\'':
                    builder.Append("|'");
                    break;
                case '\n':
                    builder.Append("|n");
                    break;
                case '\r':
                    builder.Append("|r");
                    break;
                case '[':
                    builder.Append("|[");
                    break;
                case ']':
                    builder.Append("|]");
                    break;
                default:
                    if (c < ' ' || c > 0x7e)
                    {
                        builder.Append("|0x");
                        builder.Append(((int)c).ToString("X4"));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Quotes a single argument for a Windows process command line.
    /// </summary>
    /// <param name="argument">The argument to quote.</param>
    /// <returns>The quoted argument.</returns>
    internal static string QuoteWindowsArgument(string argument)
    {
        argument = argument ?? string.Empty;

        var builder = new StringBuilder(argument.Length + 2);
        builder.Append('"');
        int backslashCount = 0;
        foreach (char c in argument)
        {
            if (c == '\\')
            {
                backslashCount++;
                continue;
            }

            if (c == '"')
            {
                builder.Append('\\', (backslashCount * 2) + 1);
                builder.Append('"');
                backslashCount = 0;
                continue;
            }

            if (backslashCount > 0)
            {
                builder.Append('\\', backslashCount);
                backslashCount = 0;
            }

            builder.Append(c);
        }

        if (backslashCount > 0)
        {
            builder.Append('\\', backslashCount * 2);
        }

        builder.Append('"');
        return builder.ToString();
    }

    /// <summary>
    /// Replaces CR and LF so a value cannot split a single-line log or command.
    /// </summary>
    /// <param name="value">The value to sanitize.</param>
    /// <returns>The sanitized value.</returns>
    internal static string ReplaceLineBreaks(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        return value.Replace("\r", " ").Replace("\n", " ");
    }
}
