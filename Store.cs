using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace MiSideQuickSave;

internal sealed class Store
{
    const int Limit = 32 * 1024 * 1024;
    readonly string folder, build;
    internal string MainPath => Path.Combine(folder, "quicksave.json");
    internal string BackupPath => Path.Combine(folder, "quicksave.backup.json");
    internal Store(string directory, string gameBuild) => (folder, build) = (directory, gameBuild);

    internal static string Fingerprint(string root, string unity)
    {
        string Hash(string path)
        {
            using var f = File.OpenRead(Path.Combine(root, path));
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(f));
        }
        return string.Join("|", File.ReadAllText(Path.Combine(root, "Data", "Version.txt")).Trim(), unity,
            Hash("GameAssembly.dll"), Hash("MiSideFull_Data/il2cpp_data/Metadata/global-metadata.dat"));
    }

    static byte[] ReadBytes(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is < 2 or > Limit) throw new InvalidDataException("Bad file length");
        byte[] bytes = new byte[(int)stream.Length];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }
        return bytes;
    }

    Snapshot Read(string file)
    {
        if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked save file refused");
        var raw = ReadBytes(file);
        if (raw[0] != 31 || raw[1] != 139) return Decode(raw);
        if (raw.Length < 18) throw new InvalidDataException("Truncated gzip");
        uint length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(raw.Length - 4));
        if (length is 0 or > Limit) throw new InvalidDataException("Invalid gzip length");
        using var source = new MemoryStream(raw, false);
        using var zip = new GZipStream(source, CompressionMode.Decompress);
        byte[] buffer = new byte[length];
        int offset = 0;
        while (offset < buffer.Length)
        {
            int n = zip.Read(buffer, offset, buffer.Length - offset);
            if (n == 0) throw new InvalidDataException("Incomplete gzip");
            offset += n;
        }
        if (zip.ReadByte() != -1) throw new InvalidDataException("Oversize gzip");
        return Decode(buffer);
    }

    static readonly HashSet<string> RequiredKeys = typeof(Snapshot).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

    // The v1 writer emits exactly these two envelope keys in this order.
    Snapshot Decode(ReadOnlySpan<byte> bytes)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 12 });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject ||
           !reader.Read() || !reader.ValueTextEquals("SHA256") || !reader.Read() ||
           reader.TokenType != JsonTokenType.String || reader.ValueSpan.Length != 64)
            throw new InvalidDataException("Bad envelope");
        string? checksum = reader.GetString();
        if (!reader.Read() || !reader.ValueTextEquals("Snapshot") || !reader.Read() ||
           reader.TokenType != JsonTokenType.StartObject) throw new InvalidDataException("Missing payload");
        int start = (int)reader.TokenStartIndex;
        var missing = new HashSet<string>(RequiredKeys, StringComparer.Ordinal);
        int tokens = 0;
        while (reader.Read() && reader.CurrentDepth > 1)
        {
            if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 2 && !missing.Remove(reader.GetString()!))
                throw new InvalidDataException("Unknown or duplicate snapshot property");
            if (++tokens > 900000 || reader.ValueSpan.Length > 24576) throw new InvalidDataException("Payload too complex");
        }
        if (missing.Count != 0) throw new InvalidDataException("Incomplete snapshot");
        var payload = bytes.Slice(start, (int)reader.BytesConsumed - start);
        if (reader.TokenType != JsonTokenType.EndObject || !reader.Read() || reader.TokenType != JsonTokenType.EndObject ||
           reader.Read() || Convert.ToHexString(SHA256.HashData(payload)) != checksum)
            throw new InvalidDataException("Checksum or envelope mismatch");
        var s = JsonSerializer.Deserialize<Snapshot>(payload) ?? throw new InvalidDataException();
        s.Check(build);
        return s;
    }

    internal (Snapshot Data, bool Backup) Load()
    {
        try { return (Read(MainPath), false); }
        catch (Exception first)
        {
            try { return (Read(BackupPath), true); }
            catch (Exception second) { throw new AggregateException("No valid snapshot", first, second); }
        }
    }

    internal void Save(Snapshot data, bool gzip)
    {
        data.Check(build);
        if ((Directory.CreateDirectory(folder).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Linked save directory refused");
        foreach (var path in new[] { MainPath, BackupPath })
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked save file refused");
        string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var raw = JsonSerializer.SerializeToUtf8Bytes(data);
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = gzip ? new GZipStream(output, CompressionLevel.Fastest, true) : null)
                using (var json = new Utf8JsonWriter(zip as Stream ?? output))
                {
                    json.WriteStartObject();
                    json.WriteString("SHA256", Convert.ToHexString(SHA256.HashData(raw)));
                    json.WritePropertyName("Snapshot");
                    json.WriteRawValue(raw);
                    json.WriteEndObject();
                }
                output.Flush(true);
            }
            var verified = Read(temp);
            if (verified.SavedUtc != data.SavedUtc) throw new InvalidDataException("Temporary file mismatch");
            var expectedHash = SHA256.HashData(ReadBytes(temp));
            if (File.Exists(MainPath))
            {
                bool valid;
                try { Read(MainPath); valid = true; }
                catch (Exception ex) when (ex is InvalidDataException or JsonException or EndOfStreamException) { valid = false; }
                File.Replace(temp, MainPath, valid ? BackupPath : null);
            }
            else File.Move(temp, MainPath);
            if (!SHA256.HashData(ReadBytes(MainPath)).AsSpan().SequenceEqual(expectedHash)) throw new IOException("Save verification failed");
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}




