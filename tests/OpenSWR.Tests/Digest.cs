using System.Numerics;
using System.Security.Cryptography;

namespace OpenSWR.Tests;

/// <summary>
/// Hash digests written as one decimal number (the digest bytes read as a big-endian unsigned integer).
/// </summary>
static class Digest
{
    /// <summary>Prints a hash as one decimal number.</summary>
    public static string Decimal(byte[] hash) => new BigInteger(hash, isUnsigned: true, isBigEndian: true).ToString();

    /// <summary>MD5 of the data as a decimal number.</summary>
    public static string Md5(byte[] data) => Decimal(MD5.HashData(data));
}
