using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Multility.Core.Security;

public sealed record FileHashes(string Md5, string Sha1, string Sha256, string Sha512)
{
    public IEnumerable<(string Name, string Value)> All =>
        [("SHA-256", Sha256), ("SHA-512", Sha512), ("SHA-1", Sha1), ("MD5", Md5)];

    /// <summary>Nome do algoritmo cujo valor confere com o esperado, ou null.</summary>
    public string? Match(string? expected)
    {
        var e = FileHasher.NormalizeHex(expected);
        if (e.Length == 0) return null;
        return All.FirstOrDefault(h => h.Value.Equals(e, StringComparison.OrdinalIgnoreCase)).Name;
    }
}

/// <summary>Calcula MD5, SHA-1, SHA-256 e SHA-512 numa única leitura do arquivo.</summary>
public static class FileHasher
{
    public static async Task<FileHashes> ComputeAsync(string path, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var sha512 = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);

        // FileShare.ReadWrite: lê também arquivos que outro programa mantém abertos para escrita (log, planilha aberta).
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, useAsync: true);
        var length = stream.Length;
        var buffer = ArrayPool<byte>.Shared.Rent(1 << 20);
        try
        {
            long done = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(0, 1 << 20), ct)) > 0)
            {
                var span = buffer.AsSpan(0, read);
                md5.AppendData(span);
                sha1.AppendData(span);
                sha256.AppendData(span);
                sha512.AppendData(span);
                done += read;
                if (length > 0) progress?.Report((double)done / length);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return new FileHashes(Hex(md5), Hex(sha1), Hex(sha256), Hex(sha512));
    }

    private static string Hex(IncrementalHash h) => Convert.ToHexStringLower(h.GetHashAndReset());

    /// <summary>Aceita o hash colado com espaços, "sha256:" na frente ou o nome do arquivo depois (formato do sha256sum).</summary>
    public static string NormalizeHex(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var t = text.Trim();
        var colon = t.IndexOf(':');
        if (colon is > 0 and < 8) t = t[(colon + 1)..].Trim();
        var first = t.Split([' ', '\t', '\n', '\r', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return first.All(Uri.IsHexDigit) ? first.ToLowerInvariant() : "";
    }
}
