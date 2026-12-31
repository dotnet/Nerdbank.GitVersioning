// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using Nerdbank.GitVersioning.ManagedGit;
using Xunit;

namespace ManagedGit;

public class MemoryMappedStreamTests
{
    [Test]
    public void Position_RejectsValuesOutsideTheMappedRange()
    {
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });

        try
        {
            using (MemoryMappedFile file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, mapName: null, capacity: 0, MemoryMappedFileAccess.Read))
            using (MemoryMappedViewAccessor accessor = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            using (var stream = new MemoryMappedStream(accessor))
            {
                // Memory-mapped views can be larger than the file (Windows rounds up to the
                // allocation granularity), so assert against the stream length rather than 4.
                Assert.True(stream.Length >= 4);

                stream.Position = 2;
                Assert.Equal(2, stream.Position);
                Assert.Equal(3, stream.ReadByte());

                Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = -1);
                Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = stream.Length + 1);
                Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = long.MaxValue);
                Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = (long)int.MaxValue + 1);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void Position_AllowsSeekingToTheEnd()
    {
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[] { 9, 8, 7 });

        try
        {
            using (MemoryMappedFile file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, mapName: null, capacity: 0, MemoryMappedFileAccess.Read))
            using (MemoryMappedViewAccessor accessor = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            using (var stream = new MemoryMappedStream(accessor))
            {
                stream.Position = stream.Length;
                Assert.Equal(stream.Length, stream.Position);
                Assert.Equal(-1, stream.ReadByte());
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
