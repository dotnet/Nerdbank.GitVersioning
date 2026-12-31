// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#nullable enable

using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;

namespace Nerdbank.GitVersioning.ManagedGit;

/// <summary>
/// A <see cref="GitPackIndexReader"/> which uses a memory-mapped file to read from the index.
/// </summary>
/// <seealso href="https://git-scm.com/docs/pack-format"/>
public unsafe class GitPackIndexMappedReader : GitPackIndexReader
{
    private readonly MemoryMappedFile file;
    private readonly MemoryMappedViewAccessor accessor;

    // The fanout table consists of
    // 256 4-byte network byte order integers.
    // The N-th entry of this table records the number of objects in the corresponding pack,
    // the first byte of whose object name is less than or equal to N.
    private readonly int[] fanoutTable = new int[257];
    private readonly long capacity;
    private byte* ptr;

    private bool initialized;

    /// <summary>
    /// Initializes a new instance of the <see cref="GitPackIndexMappedReader"/> class.
    /// </summary>
    /// <param name="stream">
    /// A <see cref="FileStream"/> which points to the index file.
    /// </param>
    public GitPackIndexMappedReader(FileStream stream)
    {
        if (stream is null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        // Use the file length rather than the mapped view capacity. On Windows the view is rounded
        // up to the allocation granularity, which would otherwise hide a truncated index.
        this.capacity = stream.Length;
        this.file = MemoryMappedFile.CreateFromFile(stream, mapName: null, capacity: 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
        this.accessor = this.file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        this.accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref this.ptr);
    }

    /// <inheritdoc/>
    public override (long? Offset, GitObjectId? ObjectId) GetOffset(Span<byte> objectId, bool endsWithHalfByte = false)
    {
        this.Initialize();

        if (objectId.Length == 0 || objectId.Length > 20)
        {
            throw new ArgumentException("The object ID must contain between 1 and 20 bytes.", nameof(objectId));
        }

        int packStart = this.fanoutTable[objectId[0]];
        int packEnd = this.fanoutTable[objectId[0] + 1];
        int objectCount = this.fanoutTable[256];

        if (packStart < 0 || packEnd < packStart || packEnd > objectCount)
        {
            throw new GitException("The pack index fanout table is corrupt.");
        }

        // The fanout table is followed by a table of sorted 20-byte SHA-1 object names.
        // These are packed together without offset values to reduce the cache footprint of the binary search for a specific object name.

        // The object names start at: 4 (header) + 4 (version) + 256 * 4 (fanout table) + 20 * (packStart)
        // and end at                 4 (header) + 4 (version) + 256 * 4 (fanout table) + 20 * (packEnd)
        int i = 0;
        int order = 0;

        // Preserve the historical inclusive upper bound used by the binary search, but compute the
        // span length with 64-bit arithmetic so a corrupt fanout cannot overflow into a huge read.
        long tableSizeLong = 20L * (packEnd - packStart + 1L);
        if (tableSizeLong > int.MaxValue)
        {
            throw new GitException("The pack index fanout table is corrupt.");
        }

        int tableSize = (int)tableSizeLong;
        ReadOnlySpan<byte> table = this.GetSpan(4UL + 4UL + (256UL * 4UL) + (20UL * (uint)packStart), tableSize);

        int originalPackStart = packStart;

        packEnd -= originalPackStart;
        packStart = 0;

        Span<byte> buffer = stackalloc byte[20];
        while (packStart <= packEnd)
        {
            i = (packStart + packEnd) / 2;

            if (i < 0 || ((20L * i) + objectId.Length) > table.Length)
            {
                throw new GitException("The pack index object name table is truncated or corrupt.");
            }

            ReadOnlySpan<byte> comparand = table.Slice(20 * i, objectId.Length);
            if (endsWithHalfByte)
            {
                // Copy out the value to be checked so we can zero out the last four bits,
                // so that it matches the last 4 bits of the objectName that isn't supposed to be compared.
                comparand.CopyTo(buffer);
                buffer[objectId.Length - 1] &= 0xf0;
                order = buffer.Slice(0, objectId.Length).SequenceCompareTo(objectId);
            }
            else
            {
                order = comparand.SequenceCompareTo(objectId);
            }

            if (order < 0)
            {
                packStart = i + 1;
            }
            else if (order > 0)
            {
                packEnd = i - 1;
            }
            else
            {
                break;
            }
        }

        if (order != 0)
        {
            return (null, null);
        }

        if (i < 0 || (20L * (i + 1)) > table.Length)
        {
            throw new GitException("The pack index object name table is truncated or corrupt.");
        }

        // Get the offset value. It's located at:
        // 4 (header) + 4 (version) + 256 * 4 (fanout table) + 20 * objectCount (SHA1 object name table) + 4 * objectCount (CRC32) + 4 * i (offset values)
        long offsetTableStart = 4L + 4L + (256L * 4L) + (20L * objectCount) + (4L * objectCount);
        long offsetIndex = i + originalPackStart;

        // The historical binary search uses an inclusive upper bound and can land one slot past the
        // current fanout bucket (or on trailing checksum bytes in an empty index). Treat that as a miss.
        if (offsetIndex < 0 || offsetIndex >= objectCount)
        {
            return (null, null);
        }

        ReadOnlySpan<byte> offsetBuffer = this.GetSpan((ulong)(offsetTableStart + (4L * offsetIndex)), 4);
        uint offset = BinaryPrimitives.ReadUInt32BigEndian(offsetBuffer);

        if (offsetBuffer[0] < 128)
        {
            return (offset, GitObjectId.Parse(table.Slice(20 * i, 20)));
        }
        else
        {
            // If the first bit of the offset address is set, the offset is stored as a 64-bit value in the table of 8-byte offset entries,
            // which follows the table of 4-byte offset entries: "large offsets are encoded as an index into the next table with the msbit set."
            offset = offset & 0x7FFFFFFF;

            offsetBuffer = this.GetSpan((ulong)(offsetTableStart + (4L * objectCount) + (8L * offset)), 8);
            long offset64 = BinaryPrimitives.ReadInt64BigEndian(offsetBuffer);
            return (offset64, GitObjectId.Parse(table.Slice(20 * i, 20)));
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        if (this.ptr is not null)
        {
            this.accessor.SafeMemoryMappedViewHandle.ReleasePointer();
            this.ptr = null;
        }

        this.accessor.Dispose();
        this.file.Dispose();
    }

    private ReadOnlySpan<byte> GetSpan(ulong offset, int length)
    {
        if (length < 0 || offset > (ulong)this.capacity || (ulong)length > (ulong)this.capacity - offset)
        {
            throw new GitException("The pack index is truncated or corrupt.");
        }

        return new ReadOnlySpan<byte>(this.ptr + offset, length);
    }

    private void Initialize()
    {
        if (!this.initialized)
        {
            const int fanoutTableLength = 256;
            const int fanoutHeaderLength = 4 + 4 + (4 * fanoutTableLength);

            if (this.capacity < fanoutHeaderLength)
            {
                throw new GitException("The pack index is too small to contain a valid header and fanout table.");
            }

            ReadOnlySpan<byte> value = this.GetSpan(0, fanoutHeaderLength);

            ReadOnlySpan<byte> header = value.Slice(0, 4);
            int version = BinaryPrimitives.ReadInt32BigEndian(value.Slice(4, 4));
            if (!header.SequenceEqual(Header) || version != 2)
            {
                throw new GitException("The pack index header is invalid.");
            }

            int previous = 0;
            for (int i = 1; i <= fanoutTableLength; i++)
            {
                int count = BinaryPrimitives.ReadInt32BigEndian(value.Slice(4 + (4 * i), 4));
                if (count < previous)
                {
                    throw new GitException("The pack index fanout table is corrupt.");
                }

                this.fanoutTable[i] = count;
                previous = count;
            }

            int objectCount = this.fanoutTable[fanoutTableLength];

            // version 2 index: fanout header + 20-byte names + 4-byte CRCs + 4-byte offsets + two 20-byte checksums.
            // Large-offset entries are optional and are bounds-checked when they are read.
            long minimumLength = fanoutHeaderLength + (28L * objectCount) + 40L;
            if (this.capacity < minimumLength)
            {
                throw new GitException("The pack index is truncated or corrupt.");
            }

            this.initialized = true;
        }
    }
}
