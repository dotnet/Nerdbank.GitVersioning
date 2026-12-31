// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#nullable enable

namespace Nerdbank.GitVersioning.ManagedGit;

/// <summary>
/// Reads delta instructions from a <see cref="Stream"/>.
/// </summary>
/// <seealso href="https://git-scm.com/docs/pack-format#_deltified_representation"/>
public static class DeltaStreamReader
{
    /// <summary>
    /// Reads the next instruction from a <see cref="Stream"/>.
    /// </summary>
    /// <param name="stream">
    /// The stream from which to read the instruction.
    /// </param>
    /// <returns>
    /// The next instruction if found; otherwise, <see langword="null"/>.
    /// </returns>
    public static DeltaInstruction? Read(Stream stream)
    {
        int next = stream.ReadByte();

        if (next == -1)
        {
            return null;
        }

        byte instruction = (byte)next;

        DeltaInstruction value;
        value.Offset = 0;
        value.Size = 0;

        value.InstructionType = (DeltaInstructionType)((instruction & 0b1000_0000) >> 7);

        if (value.InstructionType == DeltaInstructionType.Insert)
        {
            value.Size = instruction & 0b0111_1111;
        }
        else if (value.InstructionType == DeltaInstructionType.Copy)
        {
            // offset1
            if ((instruction & 0b0000_0001) != 0)
            {
                value.Offset |= ReadByteOrThrow(stream);
            }

            // offset2
            if ((instruction & 0b0000_0010) != 0)
            {
                value.Offset |= ReadByteOrThrow(stream) << 8;
            }

            // offset3
            if ((instruction & 0b0000_0100) != 0)
            {
                value.Offset |= ReadByteOrThrow(stream) << 16;
            }

            // offset4
            if ((instruction & 0b0000_1000) != 0)
            {
                value.Offset |= ReadByteOrThrow(stream) << 24;
            }

            // size1
            if ((instruction & 0b0001_0000) != 0)
            {
                value.Size = ReadByteOrThrow(stream);
            }

            // size2
            if ((instruction & 0b0010_0000) != 0)
            {
                value.Size |= ReadByteOrThrow(stream) << 8;
            }

            // size3
            if ((instruction & 0b0100_0000) != 0)
            {
                value.Size |= ReadByteOrThrow(stream) << 16;
            }

            // Size zero is automatically converted to 0x10000.
            if (value.Size == 0)
            {
                value.Size = 0x10000;
            }
        }

        return value;
    }

    /// <summary>
    /// Reads the next instruction from a <see cref="Stream"/>.
    /// </summary>
    /// <param name="stream">
    /// The stream from which to read the instruction.
    /// </param>
    /// <returns>
    /// The next instruction if found; otherwise, <see langword="null"/>.
    /// </returns>
    public static DeltaInstruction? Read(ref ReadOnlyMemory<byte> stream)
    {
        if (stream.Length == 0)
        {
            return null;
        }

        ReadOnlySpan<byte> span = stream.Span;
        int i = 0;
        int next = span[i++];

        byte instruction = (byte)next;

        DeltaInstruction value;
        value.Offset = 0;
        value.Size = 0;

        value.InstructionType = (DeltaInstructionType)((instruction & 0b1000_0000) >> 7);

        if (value.InstructionType == DeltaInstructionType.Insert)
        {
            value.Size = instruction & 0b0111_1111;
        }
        else if (value.InstructionType == DeltaInstructionType.Copy)
        {
            // offset1
            if ((instruction & 0b0000_0001) != 0)
            {
                value.Offset |= ReadSpanByteOrThrow(span, ref i);
            }

            // offset2
            if ((instruction & 0b0000_0010) != 0)
            {
                value.Offset |= ReadSpanByteOrThrow(span, ref i) << 8;
            }

            // offset3
            if ((instruction & 0b0000_0100) != 0)
            {
                value.Offset |= ReadSpanByteOrThrow(span, ref i) << 16;
            }

            // offset4
            if ((instruction & 0b0000_1000) != 0)
            {
                value.Offset |= ReadSpanByteOrThrow(span, ref i) << 24;
            }

            // size1
            if ((instruction & 0b0001_0000) != 0)
            {
                value.Size = ReadSpanByteOrThrow(span, ref i);
            }

            // size2
            if ((instruction & 0b0010_0000) != 0)
            {
                value.Size |= ReadSpanByteOrThrow(span, ref i) << 8;
            }

            // size3
            if ((instruction & 0b0100_0000) != 0)
            {
                value.Size |= ReadSpanByteOrThrow(span, ref i) << 16;
            }
        }

        stream = stream.Slice(i);
        return value;
    }

    private static int ReadByteOrThrow(Stream stream)
    {
        int value = stream.ReadByte();
        if (value < 0)
        {
            throw new EndOfStreamException();
        }

        return value;
    }

    private static int ReadSpanByteOrThrow(ReadOnlySpan<byte> span, ref int index)
    {
        if ((uint)index >= (uint)span.Length)
        {
            throw new EndOfStreamException();
        }

        return span[index++];
    }
}
