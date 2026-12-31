// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.IO;
using System.Threading.Tasks;
using Nerdbank.GitVersioning;
using Nerdbank.GitVersioning.ManagedGit;
using Xunit;

namespace ManagedGit;

public class GitPackMalformedInputTests
{
    [Test]
    [Timeout(5_000)]
    public async Task TruncatedOfsDelta_ThrowsInsteadOfHanging(CancellationToken cancellationToken)
    {
        // PACK header followed by an OFS_DELTA object header and then EOF.
        // ReadVariableLengthInteger previously treated ReadByte() == -1 as a continuation byte
        // because (-1 & 128) != 0, which spun forever.
        byte[] pack =
        {
            (byte)'P', (byte)'A', (byte)'C', (byte)'K',
            0, 0, 0, 2,
            0, 0, 0, 1,
            0x61, // type = OFS_DELTA, size = 1, no continuation
        };

        await AssertCompletesWithinTimeoutAsync(() => ReadPackObject(pack, offset: 12), cancellationToken);
    }

    [Test]
    [Timeout(5_000)]
    public async Task TruncatedPackHeader_ThrowsInsteadOfHanging(CancellationToken cancellationToken)
    {
        byte[] pack =
        {
            (byte)'P', (byte)'A', (byte)'C', (byte)'K',
            0, 0, 0, 2,
            0, 0, 0, 1,
            0xE1, // type = OFS_DELTA with a continued size encoding, then EOF
        };

        await AssertCompletesWithinTimeoutAsync(() => ReadPackObject(pack, offset: 12), cancellationToken);
    }

    [Test]
    [Timeout(5_000)]
    public async Task SelfReferentialOfsDelta_ThrowsInsteadOfHanging(CancellationToken cancellationToken)
    {
        byte[] pack =
        {
            (byte)'P', (byte)'A', (byte)'C', (byte)'K',
            0, 0, 0, 2,
            0, 0, 0, 1,
            0x61, // type = OFS_DELTA, size = 1
            0x00, // relative base offset 0, which points at this same object
        };

        await AssertCompletesWithinTimeoutAsync(() => ReadPackObject(pack, offset: 12), cancellationToken);
    }

    private static void ReadPackObject(byte[] packBytes, long offset)
    {
        string indexFile = Path.GetTempFileName();
        string packFile = Path.GetTempFileName();
        File.WriteAllBytes(indexFile, new byte[1072]);
        File.WriteAllBytes(packFile, packBytes);

        try
        {
            using (var gitPack = new GitPack(
                (sha, objectType) => null,
                new Lazy<FileStream>(() => File.OpenRead(indexFile)),
                () => File.OpenRead(packFile),
                GitPackNullCache.Instance))
            {
                Assert.Throws<GitException>(() => gitPack.GetObject(offset, "commit"));
            }
        }
        finally
        {
            TryDelete(indexFile);
            TryDelete(packFile);
        }
    }

    private static async Task AssertCompletesWithinTimeoutAsync(Action action, CancellationToken cancellationToken)
    {
        Task task = Task.Run(action, cancellationToken);
        Task completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(4), cancellationToken));
        Assert.Same(task, completed);
        await task;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
