// Copyright (c) .NET Foundation and Contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.IO;
using System.Reflection;
using Xunit;

public class CryptoBlobParserTests
{
    private static readonly MethodInfo TryGetPublicKeyFromPrivateKeyBlob = LoadParserMethod();

    [Test]
    public void ShortPrivateKeyBlob_ReturnsFalse()
    {
        Assert.False(TryParse(new byte[] { 0x07 }));
        Assert.False(TryParse(Array.Empty<byte>()));
        Assert.False(TryParse(null));
        Assert.False(TryParse(new byte[19]));
    }

    [Test]
    public void TruncatedModulus_ReturnsFalse()
    {
        byte[] blob = new byte[20];
        blob[0] = 0x07;
        // BitLen is stored at offset 8 (BlobHeader) + 4 (Magic) = 12.
        blob[12] = 0x00;
        blob[13] = 0x04; // 1024-bit modulus, little-endian uint
        blob[14] = 0x00;
        blob[15] = 0x00;

        Assert.False(TryParse(blob));
    }

    [Test]
    public void HugeBitLength_ReturnsFalseWithoutAllocating()
    {
        byte[] blob = new byte[20];
        blob[0] = 0x07;
        blob[12] = 0xff;
        blob[13] = 0xff;
        blob[14] = 0xff;
        blob[15] = 0x7f;

        Assert.False(TryParse(blob));
    }

    [Test]
    public void ValidPrivateKeyBlob_ReturnsPublicKey()
    {
        byte[] keyPair;
        using (Stream stream = TestUtilities.GetEmbeddedResource(@"Keys\keypair.snk"))
        {
            keyPair = new byte[stream.Length];
            int read = 0;
            while (read < keyPair.Length)
            {
                int bytesRead = stream.Read(keyPair, read, keyPair.Length - read);
                if (bytesRead == 0)
                {
                    break;
                }

                read += bytesRead;
            }
        }

        Assert.True(TryParse(keyPair, out byte[] publicKey));
        Assert.NotNull(publicKey);
        Assert.True(publicKey.Length > 0);
    }

    private static MethodInfo LoadParserMethod()
    {
        string tasksAssemblyPath = Path.Combine(AppContext.BaseDirectory, "Nerdbank.GitVersioning.Tasks.dll");
        Assembly tasksAssembly = Assembly.LoadFrom(tasksAssemblyPath);
        Type parserType = tasksAssembly.GetType("Nerdbank.GitVersioning.Tasks.CryptoBlobParser", throwOnError: true);
        return parserType.GetMethod("TryGetPublicKeyFromPrivateKeyBlob", BindingFlags.NonPublic | BindingFlags.Static);
    }

    private static bool TryParse(byte[] blob)
    {
        return TryParse(blob, out _);
    }

    private static bool TryParse(byte[] blob, out byte[] publicKey)
    {
        object[] args = { blob, null };
        bool result = (bool)TryGetPublicKeyFromPrivateKeyBlob.Invoke(null, args);
        publicKey = (byte[])args[1];
        return result;
    }
}
