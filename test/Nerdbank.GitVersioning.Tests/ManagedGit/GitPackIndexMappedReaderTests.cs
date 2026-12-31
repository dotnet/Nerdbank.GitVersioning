// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.Buffers.Binary;
using System.IO;
using Nerdbank.GitVersioning;
using Nerdbank.GitVersioning.ManagedGit;
using Xunit;

namespace ManagedGit;

public class GitPackIndexMappedReaderTests
{
    [Test]
    public void ConstructorNullTest()
    {
        Assert.Throws<ArgumentNullException>(() => new GitPackIndexMappedReader(null));
    }

    [Test]
    public void GetOffsetTest()
    {
        string indexFile = Path.GetTempFileName();

        using (Stream resourceStream = TestUtilities.GetEmbeddedResource(@"ManagedGit\pack-7d6b2c56ffb97eedb92f4e28583c093f7ee4b3d9.idx"))
        using (FileStream stream = File.Open(indexFile, FileMode.Open))
        {
            resourceStream.CopyTo(stream);
        }

        using (GitPackIndexReader reader = new GitPackIndexMappedReader(File.OpenRead(indexFile)))
        {
            // Offset of an object which is present
            Assert.Equal(12, reader.GetOffset(GitObjectId.Parse("f5b401f40ad83f13030e946c9ea22cb54cb853cd")));
            Assert.Equal(317, reader.GetOffset(GitObjectId.Parse("d6781552a0a94adbf73ed77696712084754dc274")));

            // null for an object which is not present
            Assert.Null(reader.GetOffset(GitObjectId.Empty));
        }

        try
        {
            File.Delete(indexFile);
        }
        catch (UnauthorizedAccessException)
        {
            // TBD: Figure out what's keeping a lock on the file. Seems to be unique to Windows.
        }
    }

    [Test]
    public void GetOffsetFromPartialTest()
    {
        string indexFile = Path.GetTempFileName();

        using (Stream resourceStream = TestUtilities.GetEmbeddedResource(@"ManagedGit\pack-7d6b2c56ffb97eedb92f4e28583c093f7ee4b3d9.idx"))
        using (FileStream stream = File.Open(indexFile, FileMode.Open))
        {
            resourceStream.CopyTo(stream);
        }

        using (var reader = new GitPackIndexMappedReader(File.OpenRead(indexFile)))
        {
            // Offset of an object which is present
            (long? offset, GitObjectId? objectId) = reader.GetOffset(new byte[] { 0xf5, 0xb4, 0x01, 0xf4 });
            Assert.Equal(12, offset);
            Assert.True(objectId.HasValue);
            Assert.Equal("f5b401f40ad83f13030e946c9ea22cb54cb853cd", objectId.Value.ToString());

            (offset, objectId) = reader.GetOffset(new byte[] { 0xd6, 0x78, 0x15, 0x52 });
            Assert.Equal(317, offset);
            Assert.True(objectId.HasValue);
            Assert.Equal("d6781552a0a94adbf73ed77696712084754dc274", objectId.Value.ToString());

            // null for an object which is not present
            (offset, objectId) = reader.GetOffset(new byte[] { 0x00, 0x00, 0x00, 0x00 });
            Assert.Null(offset);
            Assert.Null(objectId);
        }

        try
        {
            File.Delete(indexFile);
        }
        catch (UnauthorizedAccessException)
        {
            // TBD: Figure out what's keeping a lock on the file. Seems to be unique to Windows.
        }
    }

    [Test]
    public void TruncatedIndex_ThrowsGitException()
    {
        string indexFile = WriteTempFile(new byte[64]);
        try
        {
            using (var reader = new GitPackIndexMappedReader(File.OpenRead(indexFile)))
            {
                Assert.Throws<GitException>(() => reader.GetOffset(GitObjectId.Empty));
            }
        }
        finally
        {
            TryDelete(indexFile);
        }
    }

    [Test]
    public void InvalidHeader_ThrowsGitException()
    {
        byte[] index = CreateEmptyVersion2Index();
        index[0] = 0x00;
        string indexFile = WriteTempFile(index);
        try
        {
            using (var reader = new GitPackIndexMappedReader(File.OpenRead(indexFile)))
            {
                Assert.Throws<GitException>(() => reader.GetOffset(GitObjectId.Empty));
            }
        }
        finally
        {
            TryDelete(indexFile);
        }
    }

    [Test]
    public void CraftedFanout_ThrowsGitExceptionInsteadOfCrashing()
    {
        // 1,036-byte v2 header whose fanout entries are all 0x01000000. Previously this produced
        // an uncatchable AccessViolationException when GetSpan read past the mapped view.
        byte[] index = new byte[1036];
        index[0] = 0xff;
        index[1] = 0x74;
        index[2] = 0x4f;
        index[3] = 0x63;
        BinaryPrimitives.WriteInt32BigEndian(index.AsSpan(4, 4), 2);
        for (int i = 0; i < 256; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(index.AsSpan(8 + (i * 4), 4), 0x01000000);
        }

        string indexFile = WriteTempFile(index);
        try
        {
            using (var reader = new GitPackIndexMappedReader(File.OpenRead(indexFile)))
            {
                Assert.Throws<GitException>(() => reader.GetOffset(GitObjectId.Parse("f5b401f40ad83f13030e946c9ea22cb54cb853cd")));
            }
        }
        finally
        {
            TryDelete(indexFile);
        }
    }

    [Test]
    public void NonMonotonicFanout_ThrowsGitException()
    {
        byte[] index = CreateEmptyVersion2Index();
        BinaryPrimitives.WriteInt32BigEndian(index.AsSpan(8, 4), 5);
        BinaryPrimitives.WriteInt32BigEndian(index.AsSpan(12, 4), 1);
        string indexFile = WriteTempFile(index);
        try
        {
            using (var reader = new GitPackIndexMappedReader(File.OpenRead(indexFile)))
            {
                Assert.Throws<GitException>(() => reader.GetOffset(GitObjectId.Empty));
            }
        }
        finally
        {
            TryDelete(indexFile);
        }
    }

    [Test]
    public void EmptyVersion2Index_ReturnsNull()
    {
        string indexFile = WriteTempFile(CreateEmptyVersion2Index());
        try
        {
            using (var reader = new GitPackIndexMappedReader(File.OpenRead(indexFile)))
            {
                Assert.Null(reader.GetOffset(GitObjectId.Empty));
            }
        }
        finally
        {
            TryDelete(indexFile);
        }
    }

    private static byte[] CreateEmptyVersion2Index()
    {
        // 4-byte magic + 4-byte version + 256 fanout entries + two 20-byte checksums.
        byte[] index = new byte[4 + 4 + (256 * 4) + 40];
        index[0] = 0xff;
        index[1] = 0x74;
        index[2] = 0x4f;
        index[3] = 0x63;
        BinaryPrimitives.WriteInt32BigEndian(index.AsSpan(4, 4), 2);
        return index;
    }

    private static string WriteTempFile(byte[] content)
    {
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, content);
        return path;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (UnauthorizedAccessException)
        {
            // TBD: Figure out what's keeping a lock on the file. Seems to be unique to Windows.
        }
    }
}
