// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#nullable enable

using System.Buffers.Binary;
using System.Diagnostics;

namespace Nerdbank.GitVersioning.ManagedGit;

internal static class GitPackReader
{
    /// <summary>
    /// Git's default pack delta depth limit. Cyclic or extremely deep delta chains would otherwise recurse until the stack overflows.
    /// </summary>
    private const int MaxDeltaDepth = 50;

    private static readonly byte[] Signature = GitRepository.Encoding.GetBytes("PACK");

    [ThreadStatic]
    private static int deltaResolutionDepth;

    public static Stream GetObject(GitPack pack, Stream stream, long offset, string objectType, GitPackObjectType packObjectType)
    {
        if (pack is null)
        {
            throw new ArgumentNullException(nameof(pack));
        }

        if (stream is null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        try
        {
            // Read the signature
#if DEBUG
            stream.Seek(0, SeekOrigin.Begin);
            Span<byte> buffer = stackalloc byte[12];
            stream.ReadAll(buffer);

            Debug.Assert(buffer.Slice(0, 4).SequenceEqual(Signature));

            int versionNumber = BinaryPrimitives.ReadInt32BigEndian(buffer.Slice(4, 4));
            Debug.Assert(versionNumber == 2);

            int numberOfObjects = BinaryPrimitives.ReadInt32BigEndian(buffer.Slice(8, 4));
#endif

            stream.Seek(offset, SeekOrigin.Begin);

            (GitPackObjectType type, long decompressedSize) = ReadObjectHeader(stream);

            if (type == GitPackObjectType.OBJ_OFS_DELTA)
            {
                long baseObjectRelativeOffset = ReadVariableLengthInteger(stream);
                long baseObjectOffset = offset - baseObjectRelativeOffset;
                if (baseObjectRelativeOffset <= 0 || baseObjectOffset < 12 || baseObjectOffset >= offset)
                {
                    throw new GitException($"The pack delta at offset {offset} has an invalid base object offset.");
                }

                Stream? baseObjectStream = ResolveDeltaBase(() => pack.GetObject(baseObjectOffset, objectType), offset);
                var deltaStream = new ZLibStream(stream, decompressedSize);

                return new GitPackDeltafiedStream(baseObjectStream, deltaStream);
            }
            else if (type == GitPackObjectType.OBJ_REF_DELTA)
            {
                Span<byte> baseObjectId = stackalloc byte[20];
                stream.ReadAll(baseObjectId);
                GitObjectId parsedBaseObjectId = GitObjectId.Parse(baseObjectId);

                Stream baseObject = ResolveDeltaBase(() => pack.GetObjectFromRepository(parsedBaseObjectId, objectType)!, offset);
                var seekableBaseObject = new GitPackMemoryCacheStream(baseObject);

                var deltaStream = new ZLibStream(stream, decompressedSize);

                return new GitPackDeltafiedStream(seekableBaseObject, deltaStream);
            }

            // Tips for handling deltas: https://github.com/choffmeister/gitnet/blob/4d907623d5ce2d79a8875aee82e718c12a8aad0b/src/GitNet/GitPack.cs
            if (type != packObjectType)
            {
                throw new GitException($"An object of type {objectType} could not be located at offset {offset}.") { ErrorCode = GitException.ErrorCodes.ObjectNotFound };
            }

            return new ZLibStream(stream, decompressedSize);
        }
        catch (EndOfStreamException eof)
        {
            throw new GitException($"An object of type {objectType} could not be located at offset {offset}.", eof) { ErrorCode = GitException.ErrorCodes.ObjectNotFound };
        }
    }

    private static (GitPackObjectType ObjectType, long Length) ReadObjectHeader(Stream stream)
    {
        Span<byte> value = stackalloc byte[1];
        stream.ReadAll(value);

        var type = (GitPackObjectType)((value[0] & 0b0111_0000) >> 4);
        long length = value[0] & 0b_1111;

        if ((value[0] & 0b1000_0000) == 0)
        {
            return (type, length);
        }

        int shift = 4;

        do
        {
            if (shift >= 64)
            {
                throw new GitException("The pack object header is corrupt.");
            }

            stream.ReadAll(value);
            length = length | ((value[0] & 0b0111_1111L) << shift);
            shift += 7;
        }
        while ((value[0] & 0b1000_0000) != 0);

        return (type, length);
    }

    private static long ReadVariableLengthInteger(Stream stream)
    {
        long offset = -1;
        int b;
        int bytesRead = 0;

        do
        {
            offset++;
            b = stream.ReadByte();
            if (b < 0)
            {
                throw new EndOfStreamException();
            }

            offset = (offset << 7) + (b & 127);
            bytesRead++;
            if (bytesRead > 10)
            {
                throw new GitException("The pack delta offset encoding is corrupt.");
            }
        }
        while ((b & 128) != 0);

        return offset;
    }

    private static Stream ResolveDeltaBase(Func<Stream> resolveBase, long offset)
    {
        if (deltaResolutionDepth >= MaxDeltaDepth)
        {
            throw new GitException($"The pack delta chain at offset {offset} is too deep or cyclic.");
        }

        deltaResolutionDepth++;
        try
        {
            Stream? baseObjectStream = resolveBase();
            if (baseObjectStream is null)
            {
                throw new GitException($"The base object for the pack delta at offset {offset} could not be located.") { ErrorCode = GitException.ErrorCodes.ObjectNotFound };
            }

            return baseObjectStream;
        }
        finally
        {
            deltaResolutionDepth--;
        }
    }
}
